using System.Globalization;
using System.Runtime.InteropServices;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.Status;

/// <summary>History of one graph: a fixed ring buffer, written by a sampler thread and read when painting.</summary>
internal sealed class Series(int capacity)
{
    private readonly object _lock = new();
    private readonly float[] _values = new float[Math.Max(2, capacity)];
    private int _head, _count;

    public int Capacity => _values.Length;
    public float Latest { get; private set; }

    public void Add(float v)
    {
        lock (_lock)
        {
            _values[_head] = v;
            _head = (_head + 1) % _values.Length;
            if (_count < _values.Length) _count++;
            Latest = v;
        }
    }

    /// <summary>Copies the history, oldest first, into <paramref name="dst"/>; returns how many values were copied.</summary>
    public int CopyTo(Span<float> dst)
    {
        lock (_lock)
        {
            int n = Math.Min(_count, dst.Length);
            int start = (_head - n + _values.Length) % _values.Length;
            for (int i = 0; i < n; i++) dst[i] = _values[(start + i) % _values.Length];
            return n;
        }
    }
}

/// <summary>What a graph panel shows: its series, value text and scale.</summary>
internal sealed class GraphData(string kind, int capacity)
{
    public string Kind { get; } = kind;
    public Series Main { get; } = new(capacity);
    /// <summary>Upload for the network graph.</summary>
    public Series? Second { get; init; }
    /// <summary>Fixed top of the scale, or 0 to scale to the largest value shown.</summary>
    public float ScaleMax { get; init; }
    /// <summary>Smallest automatic scale (so that idle noise doesn't fill the graph).</summary>
    public float ScaleFloor { get; init; } = 1;
    public volatile string Label = "";
    public volatile string Value = "";
    public volatile bool Available = true;
}

/// <summary>
/// Samples CPU usage, CPU frequency, temperature, GPU, RAM and network throughput on a background thread,
/// using the performance counters Task Manager uses (English names work on any Windows language). Only the
/// counters of graphs that are switched on are queried.
/// </summary>
internal sealed unsafe class PerfMonitor : IDisposable
{
    private readonly Dictionary<string, GraphData> _graphs = new(StringComparer.Ordinal);
    private Thread? _thread;
    private volatile bool _stop;
    private AutoResetEvent _wake = new(false);
    private AudioMeter? _audio;
    private int _intervalMs = 1000;
    private int _posted;

    /// <summary>Raised on the main thread after each sample (audio has its own event).</summary>
    public event Action? Updated;
    public event Action? AudioUpdated;

    public GraphData? Get(string kind) => _graphs.GetValueOrDefault(kind);

    public IReadOnlyCollection<string> Kinds => _graphs.Keys;

    private readonly ManualResetEventSlim _running = new(true);

    public bool Paused => !_running.IsSet;

    /// <summary>No samples while a game is played; the graphs go on afterwards where they stopped.</summary>
    public void SetPaused(bool paused)
    {
        if (paused == Paused) return;
        if (paused) _running.Reset();
        else _running.Set();
        if (paused)
        {
            _audio?.Dispose();
            _audio = null;
        }
        else StartAudio();
    }

    private void StartAudio()
    {
        if (_audio != null || Paused || !_graphs.TryGetValue("audio", out var audio)) return;
        _audio = new AudioMeter(audio, PostAudio);
        _audio.Start();
    }

    /// <summary>(Re)starts sampling for the given graphs; <paramref name="capacity"/> samples of history each.</summary>
    public void Configure(IReadOnlyList<string> kinds, int intervalMs, int capacity)
    {
        Stop();
        _graphs.Clear();
        _intervalMs = Math.Clamp(intervalMs, 250, 10000);
        foreach (var k in kinds)
        {
            _graphs[k] = k switch
            {
                "cpu" => new GraphData(k, capacity) { ScaleMax = 100, Label = "CPU" },
                "cpufreq" => new GraphData(k, capacity) { ScaleFloor = 1000, Label = "CPU" },
                "cputemp" => new GraphData(k, capacity) { ScaleMax = 100, Label = "TEMP" },
                "gpu" => new GraphData(k, capacity) { ScaleMax = 100, Label = "GPU" },
                "ram" => new GraphData(k, capacity) { ScaleMax = 100, Label = "RAM" },
                "net" => new GraphData(k, capacity) { Second = new Series(capacity), ScaleFloor = 64 * 1024, Label = "NET" },
                "audio" => new GraphData(k, capacity) { ScaleMax = 1, Label = "AUDIO", Second = new Series(capacity) },
                _ => new GraphData(k, capacity),
            };
        }
        if (_graphs.Count == 0) return;
        _stop = false;
        _wake = new AutoResetEvent(false);
        if (_graphs.Keys.Any(k => k != "audio"))
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "perf graphs", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }
        StartAudio();
    }

    private void Stop()
    {
        _stop = true;
        _wake.Set();
        bool paused = Paused;
        _running.Set();
        _thread?.Join(1000);
        if (paused) _running.Reset();
        _thread = null;
        _audio?.Dispose();
        _audio = null;
    }

    public void Dispose() => Stop();

    private void PostUpdated()
    {
        var h = Updated;
        if (h != null) Dispatcher.Post(() => h());
    }

    /// <summary>At most one audio repaint waits on the main thread at a time.</summary>
    private void PostAudio()
    {
        if (Interlocked.Exchange(ref _posted, 1) == 1) return;
        Dispatcher.Post(() =>
        {
            Interlocked.Exchange(ref _posted, 0);
            AudioUpdated?.Invoke();
        });
    }

    // =====================================================================================
    // Sampler thread
    // =====================================================================================

    private IntPtr _query;
    private IntPtr _cpu, _perf, _nominal, _temp, _gpu;
    private byte[] _arrayBuffer = new byte[16 * 1024];
    private NetThroughput? _net;
    private NvmlGpu? _nvml;
    private CpuTemperature? _cpuTemp;

    private void Run()
    {
        try
        {
            // Cheap sources first: NVML (NVIDIA driver) for the GPU, adapter byte counters for the network,
            // a running hardware monitor for the CPU temperature. Performance counters are the fallback.
            if (_graphs.ContainsKey("gpu")) _nvml = NvmlGpu.TryOpen();
            if (_graphs.ContainsKey("net")) _net = new NetThroughput();
            if (_graphs.ContainsKey("cputemp")) _cpuTemp = new CpuTemperature();
            OpenCounters();
            bool first = true;
            while (!_stop)
            {
                if (!_running.IsSet)
                {
                    _running.Wait();
                    if (_stop) break;
                    first = true; // rates over the whole pause would say nothing
                }
                if (_query != 0) Pdh.PdhCollectQueryData(_query);
                // Rates (CPU, network) need two samples before they have a value.
                if (!first) Sample();
                first = false;
                PostUpdated();
                _wake.WaitOne(_intervalMs);
            }
        }
        catch (Exception e)
        {
            Log.Error("perf graphs", e);
        }
        finally
        {
            if (_query != 0) Pdh.PdhCloseQuery(_query);
            _query = 0;
            _nvml?.Dispose();
            _nvml = null;
            _cpuTemp?.Dispose();
            _cpuTemp = null;
        }
    }

    private IntPtr Add(string path)
    {
        if (_query == 0) return 0;
        return Pdh.PdhAddEnglishCounterW(_query, path, 0, out var counter) == 0 ? counter : 0;
    }

    private void OpenCounters()
    {
        if (Pdh.PdhOpenQueryW(null, 0, out _query) != 0) _query = 0;
        bool Has(string k) => _graphs.ContainsKey(k);
        if (Has("cpu")) _cpu = Add(@"\Processor Information(_Total)\% Processor Utility");
        if (Has("cpufreq"))
        {
            _perf = Add(@"\Processor Information(_Total)\% Processor Performance");
            _nominal = Add(@"\Processor Information(_Total)\Processor Frequency");
        }
        if (Has("cputemp"))
        {
            _temp = Add(@"\Thermal Zone Information(*)\High Precision Temperature");
            if (_temp == 0) _temp = Add(@"\Thermal Zone Information(*)\Temperature");
        }
        // The per-process GPU engine counters are expensive to collect: only without NVML.
        if (Has("gpu") && _nvml == null) _gpu = Add(@"\GPU Engine(*engtype_3D)\Utilization Percentage");
    }

    private static bool Value(IntPtr counter, out double v)
    {
        v = 0;
        if (counter == 0) return false;
        if (Pdh.PdhGetFormattedCounterValue(counter, Pdh.FMT_DOUBLE | Pdh.FMT_NOCAP100, out _, out var value) != 0) return false;
        if (value.CStatus is not (Pdh.CSTATUS_VALID_DATA or Pdh.CSTATUS_NEW_DATA)) return false;
        v = value.DoubleValue;
        return true;
    }

    /// <summary>Sums (or takes the maximum of) every instance of a wildcard counter; <paramref name="skip"/> filters by instance name.</summary>
    private bool Instances(IntPtr counter, bool max, Func<string, bool>? skip, out double result, out int count)
    {
        result = 0;
        count = 0;
        if (counter == 0) return false;
        uint size = 0;
        uint r = Pdh.PdhGetFormattedCounterArrayW(counter, Pdh.FMT_DOUBLE | Pdh.FMT_NOCAP100, ref size, out _, null);
        if (r != Pdh.MORE_DATA) return r == 0;
        if (_arrayBuffer.Length < size) _arrayBuffer = new byte[size * 2];
        fixed (byte* buf = _arrayBuffer)
        {
            if (Pdh.PdhGetFormattedCounterArrayW(counter, Pdh.FMT_DOUBLE | Pdh.FMT_NOCAP100, ref size, out uint items, buf) != 0) return false;
            var item = (PDH_FMT_COUNTERVALUE_ITEM_W*)buf;
            for (int i = 0; i < items; i++, item++)
            {
                if (item->Value.CStatus is not (Pdh.CSTATUS_VALID_DATA or Pdh.CSTATUS_NEW_DATA)) continue;
                if (skip != null && skip(Marshal.PtrToStringUni(item->Name) ?? "")) continue;
                double v = item->Value.DoubleValue;
                result = max ? (count == 0 ? v : Math.Max(result, v)) : result + v;
                count++;
            }
        }
        return true;
    }

    private void Sample()
    {
        var inv = CultureInfo.InvariantCulture;
        foreach (var g in _graphs.Values)
        {
            switch (g.Kind)
            {
                case "cpu":
                {
                    if (Value(_cpu, out double v) || CpuFromSystemTimes(out v))
                    {
                        v = Math.Clamp(v, 0, 100);
                        g.Main.Add((float)v);
                        g.Value = $"{v:0}%";
                    }
                    break;
                }
                case "cpufreq":
                    if (Value(_perf, out double perf) && Value(_nominal, out double nominal) && nominal > 0)
                    {
                        double mhz = nominal * perf / 100;
                        g.Main.Add((float)mhz);
                        g.Value = (mhz / 1000).ToString("0.00", inv) + " GHz";
                    }
                    else
                    {
                        g.Available = false;
                        g.Value = "n/a";
                    }
                    break;
                case "cputemp":
                {
                    // Windows has no CPU temperature API without a driver: a running hardware monitor first,
                    // then the ACPI thermal zones that many laptops expose.
                    double c = 0;
                    bool ok = _cpuTemp?.Sample(out c) == true;
                    if (!ok && Instances(_temp, max: true, null, out double t, out int zones) && zones > 0)
                    {
                        c = t > 2000 ? t / 10 - 273.15 : t - 273.15;
                        ok = true;
                    }
                    if (ok)
                    {
                        g.Available = true;
                        g.Main.Add((float)c);
                        g.Value = $"{c:0}°C";
                    }
                    else
                    {
                        g.Available = false;
                        g.Value = L.T("no sensor");
                    }
                    break;
                }
                case "gpu":
                {
                    double gpu = 0, gpuTemp = -1;
                    bool ok = _nvml != null ? _nvml.Sample(out gpu, out gpuTemp) : Instances(_gpu, max: false, null, out gpu, out _);
                    if (ok)
                    {
                        gpu = Math.Clamp(gpu, 0, 100);
                        g.Main.Add((float)gpu);
                        g.Value = $"{gpu:0}%" + (gpuTemp >= 0 ? $"  {gpuTemp:0}°C" : "");
                    }
                    else
                    {
                        g.Available = false;
                        g.Value = "n/a";
                    }
                    break;
                }
                case "ram":
                {
                    MEMORYSTATUSEX m = default;
                    m.dwLength = (uint)sizeof(MEMORYSTATUSEX);
                    if (!Kernel32.GlobalMemoryStatusEx(&m)) break;
                    double used = (m.ullTotalPhys - m.ullAvailPhys) / 1073741824.0;
                    g.Main.Add(m.dwMemoryLoad);
                    g.Value = $"{m.dwMemoryLoad}%  " + used.ToString("0.0", inv) + "G";
                    break;
                }
                case "net":
                {
                    if (_net == null || !_net.Sample(out double down, out double up)) break;
                    g.Main.Add((float)down);
                    g.Second!.Add((float)up);
                    g.Value = "↓" + Rate(down) + " ↑" + Rate(up);
                    break;
                }
            }
        }
    }

    private long _prevIdle, _prevKernel, _prevUser;

    private bool CpuFromSystemTimes(out double v)
    {
        v = 0;
        if (!Kernel32.GetSystemTimes(out long idle, out long kernel, out long user)) return false;
        long di = idle - _prevIdle, total = kernel - _prevKernel + user - _prevUser;
        bool first = _prevKernel == 0;
        (_prevIdle, _prevKernel, _prevUser) = (idle, kernel, user);
        if (first || total <= 0) return false;
        v = 100.0 * (total - di) / total;
        return true;
    }

    /// <summary>Bytes per second as a short text: 820B, 64K, 1.2M.</summary>
    public static string Rate(double bytesPerSecond)
    {
        var inv = CultureInfo.InvariantCulture;
        if (bytesPerSecond < 1000) return bytesPerSecond.ToString("0", inv) + "B";
        if (bytesPerSecond < 1000 * 1024) return (bytesPerSecond / 1024).ToString("0", inv) + "K";
        double mb = bytesPerSecond / (1024 * 1024);
        return mb.ToString(mb < 10 ? "0.0" : "0", inv) + "M";
    }
}

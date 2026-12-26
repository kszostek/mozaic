using System.Globalization;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Mozaic.Platform;

namespace Mozaic.Status;

/// <summary>
/// Network throughput of the physical adapters (Ethernet, Wi-Fi), from their byte counters
/// (GetIfEntry2): much cheaper than the "Network Interface" performance counters, and virtual adapters
/// (Hyper-V, VPN filters, loopback) don't count traffic twice.
/// </summary>
internal sealed unsafe partial class NetThroughput
{
    // MIB_IF_ROW2 (x64): size and the offsets of the fields used here.
    private const int RowSize = 1352, OffIndex = 8, OffType = 1128, OffFlags = 1152, OffOperStatus = 1156,
        OffInOctets = 1208, OffOutOctets = 1280;
    private const int SoftwareLoopback = 24, OperUp = 1;

    [LibraryImport("iphlpapi.dll")] private static partial uint GetIfTable2(out IntPtr table);
    [LibraryImport("iphlpapi.dll")] private static partial void FreeMibTable(IntPtr table);
    [LibraryImport("iphlpapi.dll")] private static partial uint GetIfEntry2(byte* row);
    [LibraryImport("iphlpapi.dll")] private static partial uint GetBestInterface(uint address, out uint index);

    /// <summary>What the route to the internet goes through.</summary>
    public static NetworkKind Connection()
    {
        const uint publicAddress = 0x01010101; // 1.1.1.1: only looked up in the routing table, nothing is sent
        if (GetBestInterface(publicAddress, out uint index) != 0) return NetworkKind.None;
        var row = stackalloc byte[RowSize];
        new Span<byte>(row, RowSize).Clear();
        *(uint*)(row + OffIndex) = index;
        if (GetIfEntry2(row) != 0) return NetworkKind.Other;
        return *(int*)(row + OffType) switch { 6 => NetworkKind.Ethernet, 71 => NetworkKind.WiFi, _ => NetworkKind.Other };
    }

    private readonly byte[] _row = new byte[RowSize];
    private List<uint> _adapters = new();
    private long _lastScan = long.MinValue / 2, _lastTime;
    private ulong _lastIn, _lastOut;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

    /// <summary>Bytes per second received and sent since the last call (false on the first call).</summary>
    public bool Sample(out double down, out double up)
    {
        down = up = 0;
        long now = _clock.ElapsedMilliseconds;
        // Adapters come and go (Wi-Fi, docks): look for them again every 30 s.
        if (now - _lastScan > 30_000)
        {
            _adapters = PhysicalAdapters();
            _lastScan = now;
        }
        ulong inTotal = 0, outTotal = 0;
        fixed (byte* row = _row)
        {
            foreach (var index in _adapters)
            {
                new Span<byte>(row, RowSize).Clear();
                *(uint*)(row + OffIndex) = index;
                if (GetIfEntry2(row) != 0) continue;
                inTotal += *(ulong*)(row + OffInOctets);
                outTotal += *(ulong*)(row + OffOutOctets);
            }
        }
        bool valid = _lastTime != 0 && inTotal >= _lastIn && outTotal >= _lastOut && now > _lastTime;
        if (valid)
        {
            double seconds = (now - _lastTime) / 1000.0;
            down = (inTotal - _lastIn) / seconds;
            up = (outTotal - _lastOut) / seconds;
        }
        (_lastIn, _lastOut, _lastTime) = (inTotal, outTotal, now);
        return valid;
    }

    private static List<uint> PhysicalAdapters()
    {
        var list = new List<uint>();
        if (GetIfTable2(out var table) != 0) return list;
        try
        {
            int n = *(int*)table;
            for (int i = 0; i < n; i++)
            {
                byte* row = (byte*)table + 8 + i * RowSize;
                byte flags = row[OffFlags];
                bool hardware = (flags & 1) != 0, filter = (flags & 2) != 0;
                if (!hardware || filter) continue;
                if (*(int*)(row + OffType) == SoftwareLoopback || *(int*)(row + OffOperStatus) != OperUp) continue;
                list.Add(*(uint*)(row + OffIndex));
            }
        }
        finally
        {
            FreeMibTable(table);
        }
        return list;
    }
}

/// <summary>NVIDIA GPU usage and temperature from the driver's NVML library (nvml.dll), when present.</summary>
internal sealed unsafe class NvmlGpu : IDisposable
{
    private readonly IntPtr _lib;
    private readonly IntPtr _device;
    private readonly delegate* unmanaged<IntPtr, uint*, int> _utilization;
    private readonly delegate* unmanaged<IntPtr, int, uint*, int> _temperature;
    private readonly delegate* unmanaged<int> _shutdown;

    private NvmlGpu(IntPtr lib, IntPtr device, IntPtr util, IntPtr temp, IntPtr shutdown)
    {
        _lib = lib;
        _device = device;
        _utilization = (delegate* unmanaged<IntPtr, uint*, int>)util;
        _temperature = (delegate* unmanaged<IntPtr, int, uint*, int>)temp;
        _shutdown = (delegate* unmanaged<int>)shutdown;
    }

    public static NvmlGpu? TryOpen()
    {
        var path = Path.Combine(Environment.SystemDirectory, "nvml.dll");
        if (!File.Exists(path) || !NativeLibrary.TryLoad(path, out var lib)) return null;
        if (!NativeLibrary.TryGetExport(lib, "nvmlInit_v2", out var init) ||
            !NativeLibrary.TryGetExport(lib, "nvmlDeviceGetHandleByIndex_v2", out var byIndex) ||
            !NativeLibrary.TryGetExport(lib, "nvmlDeviceGetUtilizationRates", out var util) ||
            !NativeLibrary.TryGetExport(lib, "nvmlDeviceGetTemperature", out var temp) ||
            !NativeLibrary.TryGetExport(lib, "nvmlShutdown", out var shutdown) ||
            ((delegate* unmanaged<int>)init)() != 0)
        {
            NativeLibrary.Free(lib);
            return null;
        }
        IntPtr device = 0;
        if (((delegate* unmanaged<uint, IntPtr*, int>)byIndex)(0, &device) != 0)
        {
            ((delegate* unmanaged<int>)shutdown)();
            NativeLibrary.Free(lib);
            return null;
        }
        return new NvmlGpu(lib, device, util, temp, shutdown);
    }

    /// <summary>Busy percentage of the GPU and its temperature in °C (-1 when unknown).</summary>
    public bool Sample(out double usage, out double temperature)
    {
        uint* rates = stackalloc uint[2];
        uint t = 0;
        usage = 0;
        temperature = -1;
        if (_utilization(_device, rates) != 0) return false;
        usage = rates[0];
        if (_temperature(_device, 0, &t) == 0) temperature = t;
        return true;
    }

    public void Dispose()
    {
        _shutdown();
        NativeLibrary.Free(_lib);
    }
}

/// <summary>
/// CPU temperature. Windows has no API for it without a driver, so Mozaic reads it from a hardware monitor
/// when one runs: HWiNFO (Settings → "Shared Memory Support") or LibreHardwareMonitor (Options →
/// "Remote Web Server" → Run, port 8085). Looked for again every few seconds while neither answers.
/// </summary>
internal sealed unsafe partial class CpuTemperature : IDisposable
{
    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr OpenFileMappingW(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, string name);
    [LibraryImport("kernel32.dll")] private static partial IntPtr MapViewOfFile(IntPtr mapping, uint access, uint high, uint low, nuint bytes);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool UnmapViewOfFile(IntPtr view);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseHandle(IntPtr handle);

    private const uint FileMapRead = 4, HwinfoSignature = 0x53695748; // "HWiS"
    private IntPtr _mapping, _view;
    private long _nextTry;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

    /// <summary>Where the last value came from ("HWiNFO", "LibreHardwareMonitor"), for the panel.</summary>
    public string Source { get; private set; } = "";

    private double _lhmValue = double.NaN;
    private int _lhmBusy;
    private long _lhmNext;

    public bool Sample(out double celsius)
    {
        if (FromHwinfo(out celsius))
        {
            Source = "HWiNFO";
            return true;
        }
        // The web request runs in the background: connecting to a closed port on Windows can take a
        // while, and the sampler must not wait for it. The value shown is the latest answer.
        long now = _clock.ElapsedMilliseconds;
        if (now >= _lhmNext && Interlocked.Exchange(ref _lhmBusy, 1) == 0)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool ok = FromLibreHardwareMonitor(out double v);
                Volatile.Write(ref _lhmValue, ok ? v : double.NaN);
                _lhmNext = _clock.ElapsedMilliseconds + (ok ? 0 : 10_000);
                Volatile.Write(ref _lhmBusy, 0);
            });
        }
        celsius = Volatile.Read(ref _lhmValue);
        if (double.IsNaN(celsius)) return false;
        Source = "LibreHardwareMonitor";
        return true;
    }

    // ---- HWiNFO shared memory (hwisenssm2.h, packed): header, then reading elements.
    private bool FromHwinfo(out double celsius)
    {
        celsius = 0;
        if (_view == 0)
        {
            if (_clock.ElapsedMilliseconds < _nextTry) return false;
            _mapping = OpenFileMappingW(FileMapRead, false, @"Global\HWiNFO_SENS_SM2");
            if (_mapping == 0)
            {
                _nextTry = _clock.ElapsedMilliseconds + 10_000; // HWiNFO not running: look again later
                return false;
            }
            _view = MapViewOfFile(_mapping, FileMapRead, 0, 0, 0);
            if (_view == 0)
            {
                CloseHandle(_mapping);
                _mapping = 0;
                return false;
            }
        }
        byte* p = (byte*)_view;
        if (*(uint*)p != HwinfoSignature)
        {
            CloseHwinfo(); // HWiNFO closed ("DEAD") or shared memory switched off
            return false;
        }
        uint offReadings = *(uint*)(p + 32), sizeReading = *(uint*)(p + 36), count = *(uint*)(p + 40);
        int bestRank = int.MaxValue;
        for (uint i = 0; i < count; i++)
        {
            byte* e = p + offReadings + i * sizeReading;
            if (*(uint*)e != 1) continue; // SENSOR_TYPE_TEMP
            var label = Marshal.PtrToStringAnsi((IntPtr)(e + 12)) ?? "";
            int rank = Rank(label);
            if (rank >= bestRank) continue;
            bestRank = rank;
            celsius = *(double*)(e + 284);
        }
        return bestRank < int.MaxValue;
    }

    /// <summary>Which temperature reading describes the CPU best (lower is better; MaxValue = not a CPU reading).</summary>
    public static int Rank(string label)
    {
        string[] preferred = { "CPU (Tctl/Tdie)", "Core (Tctl/Tdie)", "CPU Package", "Package", "CPU Die (average)", "Core Max", "CPU" };
        for (int i = 0; i < preferred.Length; i++)
            if (label.StartsWith(preferred[i], StringComparison.OrdinalIgnoreCase)) return i;
        return int.MaxValue;
    }

    private void CloseHwinfo()
    {
        if (_view != 0) UnmapViewOfFile(_view);
        if (_mapping != 0) CloseHandle(_mapping);
        _view = _mapping = 0;
    }

    // ---- LibreHardwareMonitor web server: GET /data.json, a tree of hardware and sensors.
    private static bool FromLibreHardwareMonitor(out double celsius)
    {
        celsius = 0;
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ReceiveTimeout = 500, SendTimeout = 500 };
            // Cancelled rather than abandoned: a task left behind would fail later with nobody looking at it.
            using var limit = new CancellationTokenSource(200);
            socket.ConnectAsync(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 8085), limit.Token).AsTask().GetAwaiter().GetResult();
            socket.Send(Encoding.ASCII.GetBytes("GET /data.json HTTP/1.0\r\nHost: localhost\r\nConnection: close\r\n\r\n"));
            using var ms = new MemoryStream();
            var buf = new byte[16384];
            int n;
            while ((n = socket.Receive(buf)) > 0) ms.Write(buf, 0, n);
            var bytes = ms.ToArray();
            int body = IndexOf(bytes, "\r\n\r\n"u8);
            if (body < 0) return false;
            using var doc = JsonDocument.Parse(bytes.AsMemory(body + 4));
            int bestRank = int.MaxValue;
            double best = 0;
            void Walk(JsonElement node, bool cpu)
            {
                string id = node.TryGetProperty("SensorId", out var sid) ? sid.GetString() ?? "" : "";
                string image = node.TryGetProperty("ImageURL", out var img) ? img.GetString() ?? "" : "";
                bool isCpu = cpu || image.Contains("cpu", StringComparison.OrdinalIgnoreCase) || id.Contains("cpu/", StringComparison.OrdinalIgnoreCase);
                if (id.Contains("/temperature/", StringComparison.Ordinal) && isCpu && node.TryGetProperty("Text", out var text) &&
                    node.TryGetProperty("Value", out var value) && ParseNumber(value.GetString(), out double v))
                {
                    int rank = Rank(text.GetString() ?? "");
                    if (rank == int.MaxValue) rank = 1000;
                    if (rank < bestRank)
                    {
                        bestRank = rank;
                        best = v;
                    }
                }
                if (node.TryGetProperty("Children", out var kids) && kids.ValueKind == JsonValueKind.Array)
                    foreach (var k in kids.EnumerateArray()) Walk(k, isCpu);
            }
            Walk(doc.RootElement, false);
            celsius = best;
            return bestRank < int.MaxValue;
        }
        catch (Exception e) when (e is SocketException or IOException or JsonException or OperationCanceledException or ObjectDisposedException)
        {
            return false;
        }
    }

    private static int IndexOf(byte[] data, ReadOnlySpan<byte> pattern) => data.AsSpan().IndexOf(pattern);

    /// <summary>"45,3 °C" or "45.3 °C" → 45.3 (the web server formats numbers in the PC's language).</summary>
    public static bool ParseNumber(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrEmpty(text)) return false;
        var sb = new StringBuilder();
        foreach (char ch in text)
        {
            if (char.IsDigit(ch) || ch == '-') sb.Append(ch);
            else if (ch is ',' or '.') sb.Append('.');
            else if (sb.Length > 0) break;
        }
        return double.TryParse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    public void Dispose() => CloseHwinfo();
}

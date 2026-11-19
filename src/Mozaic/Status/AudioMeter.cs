using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.Status;

/// <summary>
/// The level of the sound playing on the default output device (IAudioMeterInformation, the meter of the Windows
/// volume mixer — no audio is captured). Polled 15 times a second while something plays and 4 times a second
/// when it has been silent for a while, on its own COM thread. The device is looked up again every 10 seconds,
/// so plugging in headphones switches the graph to them.
/// </summary>
internal sealed unsafe class AudioMeter(GraphData graph, Action onChanged) : IDisposable
{
    private static readonly Guid ClsidDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid IidDeviceEnumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    private static readonly Guid IidAudioMeter = new("C02216F6-8C67-4B5B-9D00-D008E73E0064");

    private const int FastMs = 66, SlowMs = 250, RefreshDeviceMs = 10000;

    private Thread? _thread;
    private volatile bool _stop;
    private readonly ManualResetEventSlim _stopped = new();

    public void Start()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "audio meter" };
        _thread.Start();
    }

    public void Dispose()
    {
        _stop = true;
        _stopped.Wait(500);
    }

    private static void Release(IntPtr p)
    {
        if (p != 0) ((delegate* unmanaged<IntPtr, uint>)(*(IntPtr**)p)[2])(p);
    }

    /// <summary>The meter of the current default output device, or 0.</summary>
    private static IntPtr OpenMeter(IntPtr enumerator)
    {
        IntPtr device = 0, meter = 0;
        // IMMDeviceEnumerator::GetDefaultAudioEndpoint(eRender, eMultimedia, &device)
        int hr = ((delegate* unmanaged<IntPtr, int, int, IntPtr*, int>)(*(IntPtr**)enumerator)[4])(enumerator, 0, 1, &device);
        if (hr < 0 || device == 0) return 0;
        var iid = IidAudioMeter;
        // IMMDevice::Activate(IID_IAudioMeterInformation, CLSCTX_ALL, null, &meter)
        hr = ((delegate* unmanaged<IntPtr, Guid*, uint, IntPtr, IntPtr*, int>)(*(IntPtr**)device)[3])(device, &iid, Ole32.CLSCTX_ALL, 0, &meter);
        Release(device);
        return hr < 0 ? 0 : meter;
    }

    /// <summary>The peak as it is (0..1); the graph scales it to the loudest recent sound, so the shape of the music shows.</summary>
    public static float Level(float peak) => peak <= 0.001f ? 0 : Math.Min(peak, 1f);

    private void Run()
    {
        IntPtr enumerator = 0, meter = 0;
        bool com = Ole32.CoInitializeEx(0, Ole32.COINIT_MULTITHREADED) >= 0;
        try
        {
            var clsid = ClsidDeviceEnumerator;
            var iid = IidDeviceEnumerator;
            if (Ole32.CoCreateInstance(&clsid, 0, Ole32.CLSCTX_ALL, &iid, out enumerator) < 0 || enumerator == 0)
            {
                graph.Available = false;
                graph.Value = "n/a";
                return;
            }
            long lastDevice = -RefreshDeviceMs;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // Samples in a row without sound; once the whole history is flat there is nothing to repaint.
            int capacity = graph.Main.Capacity, zeroRun = capacity + 1;
            uint channels = 0;
            var peaks = stackalloc float[8];
            float left = 0, right = 0;
            while (!_stop)
            {
                long now = clock.ElapsedMilliseconds;
                if (meter == 0 || now - lastDevice >= RefreshDeviceMs)
                {
                    Release(meter);
                    meter = OpenMeter(enumerator);
                    lastDevice = now;
                    channels = 0;
                    // IAudioMeterInformation::GetMeteringChannelCount
                    if (meter != 0) ((delegate* unmanaged<IntPtr, uint*, int>)(*(IntPtr**)meter)[4])(meter, &channels);
                }
                peaks[0] = peaks[1] = 0;
                // IAudioMeterInformation::GetChannelsPeakValues: left and right separately (a stereo waveform).
                if (meter != 0 && channels > 0 &&
                    ((delegate* unmanaged<IntPtr, uint, float*, int>)(*(IntPtr**)meter)[5])(meter, Math.Min(channels, 8u), peaks) < 0)
                {
                    Release(meter);
                    meter = 0; // device gone: look it up again next time
                }
                // Quick to rise, smooth to fall: a calm, flowing shape instead of flicker.
                left = Math.Max(Level(peaks[0]), left * 0.78f);
                right = Math.Max(Level(channels > 1 ? peaks[1] : peaks[0]), right * 0.78f);
                if (left < 0.01f) left = 0;
                if (right < 0.01f) right = 0;
                zeroRun = left > 0 || right > 0 ? 0 : Math.Min(zeroRun + 1, int.MaxValue - 1);
                bool idle = zeroRun > capacity;
                // Silent long enough for the whole graph to be flat: no samples, no repaints, slow polling.
                if (!idle)
                {
                    graph.Main.Add(left);
                    graph.Second?.Add(right);
                    onChanged();
                }
                Thread.Sleep(idle ? SlowMs : FastMs);
            }
        }
        catch (Exception e)
        {
            Log.Error("audio meter", e);
        }
        finally
        {
            Release(meter);
            Release(enumerator);
            if (com) Ole32.CoUninitialize();
            _stopped.Set();
        }
    }
}

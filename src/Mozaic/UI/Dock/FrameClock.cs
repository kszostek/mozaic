using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>
/// Runs a function on the main thread once per screen refresh for as long as it returns true. Idle, it costs
/// nothing: its thread sleeps until <see cref="Request"/>.
/// </summary>
internal sealed class FrameClock : IDisposable
{
    private readonly Func<bool> _frame;
    private readonly ManualResetEventSlim _wake = new();
    private volatile bool _active, _stop;
    private int _pending;

    public FrameClock(Func<bool> frame)
    {
        _frame = frame;
        new Thread(Run) { IsBackground = true, Name = "dock frames" }.Start();
    }

    /// <summary>At least one more frame, please (main thread).</summary>
    public void Request()
    {
        if (_active) return;
        _active = true;
        _wake.Set();
    }

    private void Run()
    {
        while (!_stop)
        {
            _wake.Wait();
            while (_active && !_stop)
            {
                long t = Environment.TickCount64;
                // Without composition (screen off, locked) the wait returns at once.
                if (Dwm.DwmFlush() != 0 || Environment.TickCount64 - t < 1) Thread.Sleep(8);
                if (Interlocked.Exchange(ref _pending, 1) == 0) Dispatcher.Post(OnFrame);
            }
        }
    }

    private void OnFrame()
    {
        Interlocked.Exchange(ref _pending, 0);
        if (!_active || _stop) return;
        // Anything that asks for a frame while this one is drawn must not be lost.
        _active = false;
        _wake.Reset();
        bool more = false;
        try { more = _frame(); }
        catch (Exception e) { Log.Error("dock frame", e); }
        if (more) Request();
    }

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
    }
}

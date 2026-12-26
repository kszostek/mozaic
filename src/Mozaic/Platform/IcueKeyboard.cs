using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Mozaic.Platform;

/// <summary>
/// The key lights of Corsair keyboards through iCUE (iCUE SDK 4). Mozaic's colors are a layer on top of the lighting
/// set in iCUE: transparent while nothing is shown, so the user's own lighting comes back by itself, also when Mozaic
/// ends in any way. All calls are made on a thread of their own, as they wait for iCUE.
/// </summary>
internal sealed unsafe class IcueKeyboard : IDisposable
{
    // Structures of iCUESDK.h (x64).
    [StructLayout(LayoutKind.Sequential)]
    private struct Version3 { public int Major, Minor, Patch; }

    [StructLayout(LayoutKind.Sequential)]
    private struct SessionStateChanged { public int State; public Version3 Client, Server, Host; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfo
    {
        public int Type;
        public fixed byte Id[IdSize];
        public fixed byte Serial[IdSize];
        public fixed byte Model[IdSize];
        public int LedCount, ChannelCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LedPosition { public uint Id; public double X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct LedColor { public uint Id; public byte R, G, B, A; }

    private const int IdSize = 128, MaxDevices = 64, MaxLeds = 512, KeyboardType = 1;
    private const int DeviceConnectionEvent = 1;
    private const int StateTimeout = 3, StateRefused = 4, StateLost = 5, StateConnected = 6;
    private const int ErrorNotConnected = 1, ErrorDeviceNotFound = 6;
    /// <summary>Above other programs that light the keyboard (128) and iCUE itself (127).</summary>
    private const uint LayerPriority = 200;
    /// <summary>LED groups that are keys: 0 = the keyboard, 1 = G keys. Logos and light bars keep their colors.</summary>
    private const uint LastKeyGroup = 1;

    private sealed record Keyboard(byte[] Id, string Model, uint[] Keys);

    private static volatile IcueKeyboard? s_current;

    private delegate* unmanaged<delegate* unmanaged<void*, SessionStateChanged*, void>, void*, int> _connect;
    private delegate* unmanaged<int> _disconnect;
    private delegate* unmanaged<int*, int, DeviceInfo*, int*, int> _getDevices;
    private delegate* unmanaged<byte*, int, LedPosition*, int*, int> _getLedPositions;
    private delegate* unmanaged<delegate* unmanaged<void*, int*, void>, void*, int> _subscribe;
    private delegate* unmanaged<byte*, int, LedColor*, int> _setLedColors;
    private delegate* unmanaged<uint, int> _setLayerPriority;

    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private volatile bool _stop;
    private volatile int _state;
    private volatile string _icueVersion = "", _problem = "";
    private int _devicesChanged;
    private volatile IReadOnlyDictionary<int, uint>? _wanted;
    private volatile Keyboard[] _keyboards = Array.Empty<Keyboard>();

    public string LibraryPath { get; }

    public IcueKeyboard(string libraryPath)
    {
        LibraryPath = libraryPath;
        s_current = this;
        _thread = new Thread(Run) { IsBackground = true, Name = "Mozaic keyboard lights" };
        _thread.Start();
    }

    /// <summary>Lights the given LEDs (LED → 0xRRGGBB) and switches the other keys off; null = the lighting of iCUE.</summary>
    public void Show(IReadOnlyDictionary<int, uint>? colors)
    {
        _wanted = colors;
        _wake.Set();
    }

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        // iCUE takes the colors away with the connection, so it doesn't matter if this takes longer.
        _thread.Join(500);
    }

    private bool Load()
    {
        if (!NativeLibrary.TryLoad(LibraryPath, out var lib)) return false; // stays loaded: it has threads of its own
        bool ok = true;
        IntPtr Export(string name)
        {
            if (NativeLibrary.TryGetExport(lib, name, out var p)) return p;
            ok = false;
            return 0;
        }
        _connect = (delegate* unmanaged<delegate* unmanaged<void*, SessionStateChanged*, void>, void*, int>)Export("CorsairConnect");
        _disconnect = (delegate* unmanaged<int>)Export("CorsairDisconnect");
        _getDevices = (delegate* unmanaged<int*, int, DeviceInfo*, int*, int>)Export("CorsairGetDevices");
        _getLedPositions = (delegate* unmanaged<byte*, int, LedPosition*, int*, int>)Export("CorsairGetLedPositions");
        _subscribe = (delegate* unmanaged<delegate* unmanaged<void*, int*, void>, void*, int>)Export("CorsairSubscribeForEvents");
        _setLedColors = (delegate* unmanaged<byte*, int, LedColor*, int>)Export("CorsairSetLedColors");
        _setLayerPriority = (delegate* unmanaged<uint, int>)Export("CorsairSetLayerPriority");
        return ok;
    }

    private void Run()
    {
        try
        {
            if (!Load())
            {
                _problem = "library";
                Log.Warn("keyboard lights: cannot use " + LibraryPath);
                return;
            }
            int error = _connect(&OnStateChanged, null);
            if (error != 0)
            {
                _problem = "library";
                Log.Warn($"keyboard lights: CorsairConnect failed ({error})");
                return;
            }
            IReadOnlyDictionary<int, uint>? shown = null;
            while (true)
            {
                _wake.WaitOne();
                if (_stop) break;
                if (_state != StateConnected)
                {
                    // The SDK keeps trying to connect by itself.
                    _keyboards = Array.Empty<Keyboard>();
                    shown = null;
                    continue;
                }
                if (Interlocked.Exchange(ref _devicesChanged, 0) != 0)
                {
                    ReadKeyboards();
                    shown = null;
                }
                var wanted = _wanted;
                if (ReferenceEquals(wanted, shown)) continue;
                foreach (var k in _keyboards) Send(k, wanted);
                shown = wanted;
            }
            if (shown != null && _state == StateConnected)
                foreach (var k in _keyboards) Send(k, null);
            _disconnect();
        }
        catch (Exception e)
        {
            _problem = "error";
            Log.Error("keyboard lights", e);
        }
    }

    [UnmanagedCallersOnly]
    private static void OnStateChanged(void* context, SessionStateChanged* e)
    {
        if (s_current is not { } k || e == null) return;
        int state = e->State;
        if (e->Host.Major != 0) k._icueVersion = $"{e->Host.Major}.{e->Host.Minor}.{e->Host.Patch}";
        if (state == k._state) return;
        k._state = state;
        if (state == StateConnected)
        {
            Interlocked.Exchange(ref k._devicesChanged, 1);
            Log.Info("keyboard lights: connected to iCUE " + k._icueVersion);
        }
        else if (state is StateRefused or StateLost)
        {
            Log.Info(state == StateLost ? "keyboard lights: iCUE closed the connection" : "keyboard lights: iCUE does not allow other programs to control the lights");
        }
        k._wake.Set();
    }

    [UnmanagedCallersOnly]
    private static void OnEvent(void* context, int* e)
    {
        if (s_current is not { } k || e == null || *e != DeviceConnectionEvent) return;
        Interlocked.Exchange(ref k._devicesChanged, 1);
        k._wake.Set();
    }

    private void ReadKeyboards()
    {
        // First the notifications, then the list: a keyboard that iCUE finds in between is not missed.
        _subscribe(&OnEvent, null);
        _setLayerPriority(LayerPriority);
        var list = new List<Keyboard>();
        int filter = KeyboardType, count = 0;
        var devices = new DeviceInfo[MaxDevices];
        var leds = new LedPosition[MaxLeds];
        fixed (DeviceInfo* d = devices)
        fixed (LedPosition* l = leds)
        {
            int error = _getDevices(&filter, MaxDevices, d, &count);
            if (error != 0)
            {
                Log.Warn($"keyboard lights: CorsairGetDevices failed ({error})");
                count = 0;
            }
            for (int i = 0; i < Math.Min(count, MaxDevices); i++)
            {
                int n = 0;
                if (_getLedPositions(d[i].Id, MaxLeds, l, &n) != 0) continue;
                var keys = new List<uint>();
                for (int j = 0; j < Math.Min(n, MaxLeds); j++)
                    if (l[j].Id >> 16 <= LastKeyGroup) keys.Add(l[j].Id);
                if (keys.Count == 0) continue;
                var id = new Span<byte>(d[i].Id, IdSize).ToArray();
                id[^1] = 0;
                list.Add(new Keyboard(id, Text(d[i].Model), keys.ToArray()));
            }
        }
        if (string.Join('|', list.Select(k => k.Model)) != string.Join('|', _keyboards.Select(k => k.Model)))
            Log.Info("keyboard lights: " + (list.Count == 0 ? "no keyboard" : string.Join(", ", list.Select(k => $"{k.Model} ({k.Keys.Length} keys)"))));
        _keyboards = list.ToArray();
    }

    private static string Text(byte* s)
    {
        int n = 0;
        while (n < IdSize && s[n] != 0) n++;
        return Encoding.UTF8.GetString(s, n);
    }

    private void Send(Keyboard keyboard, IReadOnlyDictionary<int, uint>? colors)
    {
        var leds = new LedColor[keyboard.Keys.Length];
        for (int i = 0; i < leds.Length; i++)
        {
            leds[i].Id = keyboard.Keys[i];
            if (colors == null) continue; // transparent
            leds[i].A = 255;
            if (keyboard.Keys[i] > 0xFFFF || !colors.TryGetValue((int)keyboard.Keys[i], out uint rgb)) continue; // off
            (leds[i].R, leds[i].G, leds[i].B) = ((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }
        int error;
        fixed (byte* id = keyboard.Id)
        fixed (LedColor* l = leds)
            error = _setLedColors(id, leds.Length, l);
        if (error == 0) return;
        if (error == ErrorDeviceNotFound) Interlocked.Exchange(ref _devicesChanged, 1);
        if (error != ErrorNotConnected) Log.Warn($"keyboard lights: CorsairSetLedColors failed ({error})");
    }

    /// <summary>For the settings app and the tests.</summary>
    public string State =>
        _problem.Length > 0 ? _problem
        : _state == StateConnected ? _keyboards.Length > 0 ? "connected" : "no_keyboard"
        : _state == StateRefused ? "refused"
        : _state == StateTimeout || _state == StateLost ? "no_icue"
        : "connecting";

    public void Write(Utf8JsonWriter w)
    {
        w.WriteString("icue", _icueVersion);
        w.WriteStartArray("keyboards");
        foreach (var k in _keyboards) w.WriteStringValue(k.Model);
        w.WriteEndArray();
    }
}

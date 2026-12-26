using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.Status;

internal enum NetworkKind { None, Ethernet, WiFi, Other }

/// <summary>What the status icons next to the clock show.</summary>
/// <param name="Volume">0..100, or -1 without an output device.</param>
/// <param name="Battery">0..100, or -1 without a battery.</param>
internal sealed record SystemState(NetworkKind Network, int Volume, bool Muted, int Battery, bool Charging)
{
    public static readonly SystemState Unknown = new(NetworkKind.Ethernet, 50, false, -1, false);
}

/// <summary>Volume, connection and battery, looked at every two seconds on the shell thread.</summary>
internal static unsafe class SystemStatus
{
    private static IntPtr s_devices;

    public static SystemState Query()
    {
        int volume = -1;
        bool muted = false;
        if (s_devices == 0) s_devices = Com.Create("BCDE0395-E52F-467C-8E3D-C4579291692E", "A95664D2-9614-4F35-A746-DE8DB63617E6");
        if (s_devices != 0)
        {
            IntPtr device = 0, endpoint = 0;
            // GetDefaultAudioEndpoint(eRender, eMultimedia), Activate(IID_IAudioEndpointVolume)
            if (((delegate* unmanaged<IntPtr, int, int, IntPtr*, int>)Com.Method(s_devices, 4))(s_devices, 0, 1, &device) >= 0 && device != 0)
            {
                var iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
                if (((delegate* unmanaged<IntPtr, Guid*, uint, IntPtr, IntPtr*, int>)Com.Method(device, 3))(device, &iid, Ole32.CLSCTX_ALL, 0, &endpoint) >= 0 && endpoint != 0)
                {
                    float level = 0;
                    int mute = 0;
                    if (((delegate* unmanaged<IntPtr, float*, int>)Com.Method(endpoint, 9))(endpoint, &level) >= 0) volume = (int)Math.Round(level * 100);
                    if (((delegate* unmanaged<IntPtr, int*, int>)Com.Method(endpoint, 15))(endpoint, &mute) >= 0) muted = mute != 0;
                    Com.Release(ref endpoint);
                }
                Com.Release(ref device);
            }
        }
        int battery = -1;
        bool charging = false;
        if (Kernel32.GetSystemPowerStatus(out var p) && (p.BatteryFlag & 128) == 0 && p.BatteryFlag != 255 && p.BatteryLifePercent <= 100)
        {
            battery = p.BatteryLifePercent;
            charging = p.ACLineStatus == 1;
        }
        return new SystemState(NetThroughput.Connection(), volume, muted, battery, charging);
    }
}

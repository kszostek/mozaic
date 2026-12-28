using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using Mozaic.Core;
using Mozaic.Core.Config;
using Mozaic.Platform;
using Mozaic.Status;

namespace Mozaic.UI;

/// <summary>
/// --render-dock picture.png: draws the dock of the primary monitor into a file, with the real pinned programs and
/// wallpaper but made-up graphs and notification area icons. Shows no window and changes nothing.
/// </summary>
internal static unsafe class DockPicture
{
    public static int Run(AppOptions opts)
    {
        var (cfg, path) = LoadConfig(opts);
        var monitors = Monitors.Enumerate();
        var monitor = monitors.Find(m => m.Primary) ?? monitors[0];
        var screen = monitors.Select(m => m.Bounds).Aggregate((a, b) =>
            new Rect(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom)));

        var graphs = cfg.Dock.Graphs.ToDictionary(k => k, k => Sample(k, Math.Max(10, cfg.Dock.GraphWidth / 2)));
        var skin = cfg.Skin == "neumorphism" ? NeuSkin.Create(cfg, SystemTheme.IsDark()) : null;
        var data = new DockData { GetConfig = () => cfg, GetSkin = () => skin, Graph = k => graphs.GetValueOrDefault(k) };
        var view = new DockView { Data = data, Headless = true, Area = monitor.Bounds, Dpi = monitor.Dpi };
        Backdrop? sharp = null;
        using var done = new ManualResetEventSlim();
        ShellApps.Post(() =>
        {
            try
            {
                var pins = cfg.Dock.Pins.Select(p => new TaskbarPins.Pin(p.Name ?? "", TaskbarPins.Resolve(p.Target, path))).ToList();
                if (pins.Count == 0) pins = TaskbarPins.Read();
                foreach (var p in pins)
                {
                    var i = ShellApps.Describe(p.Target, p.Name);
                    Log.Info($"pin \"{p.Name}\" → {p.Target}: {(i == null ? "not found" : $"id {i.AppId}, exe {i.ExePath}, icon {i.Icon?.Size.ToString() ?? "none"}")}");
                    data.Apps.Add(new DockApp { Key = "pin " + p.Target, Pinned = true, Name = p.Name, Target = p.Target, AppId = i?.AppId, ExePath = i?.ExePath, Icon = i?.Icon });
                }
                var source = opts.RenderWallpaper != null ? new Wallpaper.Source(opts.RenderWallpaper, 4, 0, default) : Wallpaper.Find(monitor.Bounds)!;
                Log.Info($"wallpaper {source}");
                view.Backdrop = Wallpaper.Render(source, monitor.Bounds, screen, DockManager.BackdropArea(view), 4, blur: true);
                var strip = monitor.Bounds with { Top = monitor.Bounds.Bottom - view.S(260) };
                sharp = Wallpaper.Render(source, monitor.Bounds, screen, strip, 1, blur: false);
                data.System = SystemStatus.Query();
                data.Tray = SampleTray(data.Apps);
            }
            finally
            {
                done.Set();
            }
        });
        done.Wait(30_000);
        if (sharp == null) return 1;

        // Some of them "run".
        for (int i = 0; i < data.Apps.Count; i++)
        {
            if (i % 3 != 0) continue;
            for (int n = 0; n < 1 + i % 2; n++) data.Apps[i].Windows.Add(1 + i * 10 + n);
            data.Apps[i].Active = i == 3;
        }

        var dock = new Dock(view);
        dock.Arrange();
        var watch = Stopwatch.StartNew();
        dock.Frame(0);
        Log.Info($"first frame: {watch.Elapsed.TotalMilliseconds:0.0} ms");
        if (opts.RenderDockMouse >= 0)
        {
            var (l, r) = dock.Apps.Extent;
            dock.Apps.Preview((int)(l + (r - l) * opts.RenderDockMouse));
            watch.Restart();
            const int frames = 60;
            for (int i = 1; i <= frames; i++)
            {
                dock.Apps.Refresh();
                dock.Frame(i * 16);
            }
            Log.Info($"magnified frame: {watch.Elapsed.TotalMilliseconds / frames:0.00} ms");
        }

        // Put together what the screen would show.
        var area = sharp.Area;
        var px = new uint[area.Width * area.Height];
        for (int y = 0; y < area.Height; y++) sharp.Row(area.Top + y, area.Left, px.AsSpan(y * area.Width, area.Width));
        if (skin is { Desk: true }) Array.Fill(px, 0xFF000000 | skin.Palette.Base);
        foreach (var p in dock.Panels)
            if (p.Picture is { } pic) Overlay(pic.Pixels, pic.X - area.Left, pic.Y - area.Top, px, area.Width, area.Height);
        if (dock.Panels.Any(p => p.Tip != null) && dock.Tip.Picture is { } tip) Overlay(tip.Pixels, tip.X - area.Left, tip.Y - area.Top, px, area.Width, area.Height);
        WritePng(opts.RenderDockPath!, area.Width, area.Height, px);
        Log.Info("wrote " + opts.RenderDockPath);
        return 0;
    }

    internal static (MozaicConfig Config, string Path) LoadConfig(AppOptions opts)
    {
        var path = opts.ConfigPath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "mozaic", "config");
        return (File.Exists(path) ? ConfigParser.Parse(File.ReadAllText(path), path) : ConfigParser.Parse(DefaultConfig.Text), path);
    }

    /// <summary>Puts a panel on the picture of the screen.</summary>
    internal static void Overlay(LayeredSurface s, int left, int top, uint[] px, int width, int height)
    {
        for (int y = Math.Max(0, -top); y < s.Height && top + y < height; y++)
        {
            for (int x = Math.Max(0, -left); x < s.Width && left + x < width; x++)
            {
                ref uint p = ref px[(top + y) * width + left + x];
                p = PixelImage.Over(s.Bits[y * s.Width + x], 0xFF000000 | p);
            }
        }
    }

    internal static GraphData Sample(string kind, int capacity)
    {
        var rnd = new Random(kind.Length * 31 + kind[0]);
        var g = new GraphData(kind, capacity)
        {
            ScaleMax = kind is "net" or "cpufreq" ? 0 : kind == "audio" ? 1 : 100,
            ScaleFloor = kind == "net" ? 65536 : 1000,
            Second = kind is "net" or "audio" ? new Series(capacity) : null,
            Label = kind switch { "cpu" or "cpufreq" => "CPU", "cputemp" => "TEMP", _ => kind.ToUpperInvariant() },
            Value = kind switch { "cpu" => "23%", "cpufreq" => "4.42 GHz", "cputemp" => "61°C", "gpu" => "38%", "ram" => "47%", "net" => "↓ 8.4 ↑ 0.6 MB/s", _ => "" },
        };
        double a = rnd.NextDouble() * 6, b = 2 + rnd.NextDouble() * 3;
        for (int i = 0; i < capacity; i++)
        {
            double t = i / (double)capacity * 6;
            double v = kind switch
            {
                "ram" => 45 + 3 * Math.Sin(t),
                "cputemp" => 55 + 8 * Math.Sin(t + a) + 2 * Math.Sin(t * b * 2),
                "cpufreq" => 4000 + 500 * Math.Sin(t * b) * Math.Sin(t * 2),
                "net" => 9e6 * Math.Pow(Math.Max(0, Math.Sin(t * 1.4 + a)), 2) + 2e5,
                "audio" => 0.75 * Math.Abs(Math.Sin(t * 9 + a) * Math.Sin(t * 2.3)) + 0.12 * rnd.NextDouble(),
                _ => 28 + 20 * Math.Sin(t * b + a) + 14 * rnd.NextDouble(),
            };
            g.Main.Add((float)Math.Max(0, v));
            g.Second?.Add((float)(kind == "audio" ? v * (0.7 + 0.3 * rnd.NextDouble()) : 6e5 + 9e5 * Math.Max(0, Math.Sin(t * 3))));
        }
        return g;
    }

    private static List<TrayItem> SampleTray(List<DockApp> apps)
    {
        var list = new List<TrayItem>();
        foreach (var a in apps.Where(a => a.Icon != null).Reverse().Take(9))
            list.Add(new TrayItem(1, (uint)list.Count, Guid.Empty, 0, 4, a.Name, true, false, a.Name + ".exe", a.Icon));
        return list;
    }

    internal static void WritePng(string path, int width, int height, uint[] rgb)
    {
        using var file = File.Create(path);
        file.Write(stackalloc byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10 });
        void Chunk(string type, ReadOnlySpan<byte> body)
        {
            var chunk = new byte[body.Length + 12];
            BinaryPrimitives.WriteInt32BigEndian(chunk, body.Length);
            for (int i = 0; i < 4; i++) chunk[4 + i] = (byte)type[i];
            body.CopyTo(chunk.AsSpan(8));
            uint crc = 0xFFFFFFFF;
            for (int i = 4; i < chunk.Length - 4; i++)
            {
                crc ^= chunk[i];
                for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
            BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(chunk.Length - 4), ~crc);
            file.Write(chunk);
        }
        var head = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(head, width);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), height);
        head[8] = 8; // bits per channel
        head[9] = 2; // RGB
        Chunk("IHDR", head);
        using var data = new MemoryStream();
        using (var z = new ZLibStream(data, CompressionLevel.Optimal, leaveOpen: true))
        {
            var row = new byte[1 + width * 3];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    uint c = rgb[y * width + x];
                    row[1 + x * 3] = (byte)(c >> 16);
                    row[2 + x * 3] = (byte)(c >> 8);
                    row[3 + x * 3] = (byte)c;
                }
                z.Write(row);
            }
        }
        Chunk("IDAT", data.ToArray());
        Chunk("IEND", default);
    }
}

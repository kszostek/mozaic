using Mozaic.Core;
using Mozaic.Core.Calendars;
using Mozaic.Core.Config;
using Mozaic.Platform;
using Mozaic.Status;

namespace Mozaic.UI;

/// <summary>
/// --render-sidebar picture.png: draws the side column of the primary monitor into a file, with made-up graphs and
/// events. Shows no window and changes nothing.
/// </summary>
internal static class SidePicture
{
    public static int Run(AppOptions opts)
    {
        var (cfg, _) = DockPicture.LoadConfig(opts);
        var monitors = Monitors.Enumerate();
        var monitor = monitors.Find(m => m.Primary) ?? monitors[0];
        var skin = cfg.Skin == "neumorphism" ? NeuSkin.Create(cfg, SystemTheme.IsDark()) : null;
        var graphs = cfg.Sidebar.Graphs.ToDictionary(k => k, k => DockPicture.Sample(k, Math.Max(10, cfg.Sidebar.Width / 2)));
        // Always the same day, so pictures can be compared.
        var now = new DateTime(2027, 1, 14, 10, 20, 0);
        var data = new SideData { GetConfig = () => cfg, GetSkin = () => skin, Graph = k => graphs.GetValueOrDefault(k), Now = now, Month = new DateTime(2027, 1, 1), Selected = now.Date, Calendars = 3 };
        var events = Sample(now.Date);
        data.Marks = SideManager.MarksOf(events, data.FirstVisible, data.FirstVisible.AddDays(42));
        data.Events = SideManager.OnDay(events, now.Date);

        // Below the bar and above the dock.
        int width = SideView.StripWidth(cfg.Sidebar, monitor.Dpi), top = monitor.Bounds.Top + 40, bottom = monitor.Bounds.Bottom - (cfg.Dock.Enabled ? DockView.StripHeight(cfg.Dock, monitor.Dpi) : 0);
        bool left = cfg.Sidebar.Position == "left";
        var strip = new Rect(left ? monitor.Bounds.Left : monitor.Bounds.Right - width, top, left ? monitor.Bounds.Left + width : monitor.Bounds.Right, bottom);
        var view = new SideView { Data = data, Headless = true, Area = strip, Dpi = monitor.Dpi };
        Backdrop? sharp = null;
        using var done = new ManualResetEventSlim();
        ShellApps.Post(() =>
        {
            try
            {
                var source = opts.RenderWallpaper != null ? new Wallpaper.Source(opts.RenderWallpaper, 4, 0, default) : Wallpaper.Find(monitor.Bounds)!;
                view.Backdrop = Wallpaper.Render(source, monitor.Bounds, monitor.Bounds, strip, 4, blur: true);
                sharp = Wallpaper.Render(source, monitor.Bounds, monitor.Bounds, strip, 1, blur: false);
            }
            finally
            {
                done.Set();
            }
        });
        done.Wait(30_000);
        if (sharp == null) return 1;

        var column = new SideColumn(view);
        column.Arrange();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        column.Frame(0);
        Log.Info($"first frame: {watch.Elapsed.TotalMilliseconds:0.0} ms");
        watch.Restart();
        for (int i = 1; i <= 50; i++)
        {
            column.Graphs.RefreshAudio();
            column.Frame(i * 16);
        }
        Log.Info($"sound frame: {watch.Elapsed.TotalMilliseconds / 50:0.00} ms");

        var px = new uint[strip.Width * strip.Height];
        for (int y = 0; y < strip.Height; y++) sharp.Row(strip.Top + y, strip.Left, px.AsSpan(y * strip.Width, strip.Width));
        if (skin is { Desk: true }) Array.Fill(px, 0xFF000000 | skin.Palette.Base);
        foreach (var p in column.Panels)
            if (p.Picture is { } pic) DockPicture.Overlay(pic.Pixels, pic.X - strip.Left, pic.Y - strip.Top, px, strip.Width, strip.Height);
        DockPicture.WritePng(opts.RenderSidebarPath!, strip.Width, strip.Height, px);
        Log.Info("wrote " + opts.RenderSidebarPath);
        return 0;
    }

    private static List<DayEvent> Sample(DateTime today)
    {
        const uint work = 0x4285F4, home = 0x33B679, sport = 0xF4511E;
        var list = new List<DayEvent>();
        void Add(string en, string pl, int day, double from, double hours, uint color, string? place = null)
        {
            var start = today.AddDays(day).AddHours(from);
            var name = color == work ? L.Polish ? "Praca" : "Work" : color == home ? L.Polish ? "Dom" : "Home" : "Sport";
            list.Add(new DayEvent(new CalendarEvent(L.Polish ? pl : en, start, start.AddHours(hours), hours >= 24, place), name, color, true));
        }
        Add("Grandma's birthday", "Urodziny babci", 0, 0, 24, home);
        Add("Stand-up", "Stand-up", 0, 9, 0.25, work);
        Add("Design review: the new home page", "Przegląd projektu nowej strony głównej", 0, 10, 1.5, work, L.Polish ? "Sala 3" : "Room 3");
        Add("Lunch with Ola", "Obiad z Olą", 0, 13, 1, home, L.Polish ? "Bistro na rogu" : "Corner bistro");
        Add("Dentist", "Dentysta", 0, 15.5, 0.75, home);
        Add("Climbing", "Ścianka wspinaczkowa", 0, 18, 2, sport);
        foreach (int d in new[] { -10, -9, -7, -3, -2, -1, 1, 4, 5, 7, 11, 12, 14, 18 }) Add("Stand-up", "Stand-up", d, 9, 0.25, work);
        foreach (int d in new[] { -7, 7, 14, 21 }) Add("Climbing", "Ścianka", d, 18, 2, sport);
        foreach (int d in new[] { -12, -5, 2, 7, 9, 16 }) Add("Family", "Rodzina", d, 12, 2, home);
        return list;
    }
}

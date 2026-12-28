using System.Globalization;
using Mozaic.Core;
using Mozaic.Native;
using Mozaic.Platform;
using Mozaic.Status;

namespace Mozaic.UI;

/// <summary>
/// The notification area: the icons of programs that live there (in two rows), network/volume/battery, and the
/// clock. Clicks go to the programs exactly as from the Windows taskbar.
/// </summary>
internal sealed class TrayPanel : DockPanel
{
    private enum Zone { None, Icon, Status, Clock }

    private const string GlyphFont = "Segoe Fluent Icons";
    private const double PopMs = 110;

    private readonly Dictionary<string, double> _pop = new(); // icon key → 0..1
    private (Zone Zone, string? Key) _hover;
    private long _last;

    public TrayPanel(DockView view) : base(view, "Mozaic dock tray") { }

    private int Pad => V.S(10);
    private int Cell => V.S(27);
    private int IconPx => V.S(18);
    private int SectionGap => V.S(13);

    private List<TrayItem> Items
    {
        get
        {
            var ignore = V.Data.Dock.TrayIgnore;
            return V.Data.Tray.Where(i => !i.Hidden && i.Icon != null &&
                !ignore.Any(p => p.Equals(i.Process, StringComparison.OrdinalIgnoreCase) || p.Equals(i.Tip, StringComparison.OrdinalIgnoreCase))).ToList();
        }
    }

    private static int Rows(int count) => count > 3 ? 2 : 1;
    private static int Columns(int count) => (count + Rows(count) - 1) / Rows(count);

    private List<string> Glyphs()
    {
        var s = V.Data.System;
        var list = new List<string>
        {
            s.Network switch { NetworkKind.WiFi => "\uE701", NetworkKind.None => "\uF384", _ => "\uE839" },
            s.Volume < 0 || s.Muted ? "\uE74F" : s.Volume == 0 ? "\uE992" : s.Volume < 34 ? "\uE993" : s.Volume < 67 ? "\uE994" : "\uE995",
        };
        if (s.Battery >= 0)
        {
            int step = Math.Clamp(s.Battery / 10, 0, 10);
            list.Add(s.Charging
                ? step switch { 10 => "\uEA93", 9 => "\uE83E", _ => ((char)(0xE85A + step)).ToString() }
                : step == 10 ? "\uE83F" : ((char)(0xE850 + step)).ToString());
        }
        return list;
    }

    private static (string Time, string Date) Now()
    {
        var c = CultureInfo.CurrentCulture;
        var now = DateTime.Now;
        return (now.ToString("t", c), now.ToString("ddd", c) + " " + now.ToString("d", c));
    }

    private IntPtr TimeFont => V.Font(13, C.FW_SEMIBOLD);
    private IntPtr DateFont => V.Font(8.5, C.FW_NORMAL);
    private int GlyphStep => V.S(25);

    private int ClockWidth
    {
        get
        {
            var (time, date) = Now();
            return Math.Max(TextMask.Get(time, TimeFont).Width, TextMask.Get(date, DateFont).Width);
        }
    }

    private bool ShowClock => V.Data.Dock.Clock;

    public override double RestWidth
    {
        get
        {
            int n = Items.Count, w = 2 * Pad;
            if (n > 0) w += Columns(n) * Cell + SectionGap;
            w += Glyphs().Count * GlyphStep;
            if (ShowClock) w += SectionGap + ClockWidth;
            return w;
        }
    }

    // Left edges (from the panel's left edge).
    private int StatusLeft => Pad + (Items.Count > 0 ? Columns(Items.Count) * Cell + SectionGap : 0);
    private int ClockLeft => StatusLeft + Glyphs().Count * GlyphStep + SectionGap;

    /// <summary>Center of an icon, in the surface.</summary>
    private (double X, double Y) IconCenter(int index, int count)
    {
        int rows = Rows(count), columns = Columns(count), row = index / columns, column = index % columns;
        double top = V.PanelTop - OriginY, height = V.PanelHeight;
        double y = rows == 1 ? top + height / 2 : top + height / 2 + (row == 0 ? -0.5 : 0.5) * Math.Min(Cell + V.S(1), height / 2 - V.S(4));
        return (V.ShadowRoom + Pad + (column + 0.5) * Cell, y);
    }

    protected override bool Render(long now)
    {
        double dt = _last == 0 ? 16 : Math.Clamp(now - _last, 1, 50);
        bool moving = false;
        var items = Items;
        double width = RestWidth;
        bool icons = items.Count > 0, clock = ShowClock;
        int statusLeft = StatusLeft, clockLeft = ClockLeft, room = V.ShadowRoom;
        var skin = V.Data.Skin;
        DrawGlass(width, (icons, clock, statusLeft, clockLeft), () =>
        {
            double t = V.PanelTop - OriginY + 12 * V.Scale, b = V.PanelBottom - OriginY - 12 * V.Scale;
            if (skin != null)
            {
                // The icons of the programs lie in a recess.
                double edge = 6 * V.Scale;
                if (icons)
                    Neu.Shape(Surface, room + edge, t - 6 * V.Scale, room + statusLeft - SectionGap + 4 * V.Scale, b + 6 * V.Scale,
                        Math.Max(4 * V.Scale, V.SoftRadius - edge), -1, V.SoftDepth * 0.6, skin);
                if (clock) Neu.Groove(Surface, room + clockLeft - SectionGap / 2.0 - V.Scale, t, b, skin, V.Scale);
                return;
            }
            if (icons) Glass.Groove(Surface, room + statusLeft - SectionGap / 2.0 - V.Scale, t, b, V.Scale);
            if (clock) Glass.Groove(Surface, room + clockLeft - SectionGap / 2.0 - V.Scale, t, b, V.Scale);
        });
        double top = V.PanelTop - OriginY, bottom = V.PanelBottom - OriginY, middle = (top + bottom) / 2;
        uint text = skin?.Palette.Text ?? V.Data.Dock.Colors.Text;
        // What is under the mouse lights up on the glass, and rises in the neumorphic skin.
        void Highlight(double l, double t, double r, double b, double radius, double opacity, double amount)
        {
            if (skin != null) Neu.Shape(Surface, l, t, r, b, radius, amount, 3 * V.Scale, skin);
            else Glass.Pill(Surface, l, t, r, b, radius, 0xFFFFFF, opacity * amount);
        }
        void Write(TextMask mask, double x, double y, uint color)
        {
            if (skin != null) mask.Draw(Surface, x, y, color);
            else mask.DrawShadowed(Surface, x, y, color, V.Scale);
        }

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            bool hot = _hover == (Zone.Icon, item.Key);
            double pop = _pop.GetValueOrDefault(item.Key), goal = hot ? 1 : 0;
            if (pop != goal)
            {
                pop = goal > pop ? Math.Min(1, pop + dt / PopMs) : Math.Max(0, pop - dt / PopMs);
                if (pop == 0) _pop.Remove(item.Key);
                else _pop[item.Key] = pop;
                moving = true;
            }
            var (cx, cy) = IconCenter(i, items.Count);
            if (pop > 0) Highlight(cx - Cell / 2.0, cy - Cell / 2.0, cx + Cell / 2.0, cy + Cell / 2.0, 7 * V.Scale, 0.16, pop);
            double size = IconPx * (1 + 0.32 * pop * (2 - pop));
            item.Icon!.Draw(Surface, cx - size / 2, cy - size / 2, size);
            V.Data.TrayIconPlaced?.Invoke(item, Rect.FromSize(OriginX + (int)(cx - Cell / 2.0), OriginY + (int)(cy - Cell / 2.0), Cell, Cell));
        }
        foreach (var gone in _pop.Keys.Where(k => items.All(i => i.Key != k)).ToList()) _pop.Remove(gone);

        // Network, volume, battery.
        var glyphs = Glyphs();
        if (_hover.Zone == Zone.Status)
            Highlight(room + statusLeft, middle - 17 * V.Scale, room + statusLeft + glyphs.Count * GlyphStep, middle + 17 * V.Scale, 9 * V.Scale, 0.14, 1);
        for (int i = 0; i < glyphs.Count; i++)
        {
            var mask = TextMask.Get(glyphs[i], Fonts.Get(GlyphFont, 12, V.Dpi, C.FW_NORMAL));
            Write(mask, room + statusLeft + (i + 0.5) * GlyphStep - mask.Width / 2.0, middle - mask.Height / 2.0, text);
        }

        if (clock)
        {
            var (time, date) = Now();
            var t = TextMask.Get(time, TimeFont);
            var d = TextMask.Get(date, DateFont);
            int w = ClockWidth;
            double cx = room + clockLeft + w / 2.0, y = middle - (t.Height + d.Height) / 2.0;
            if (_hover.Zone == Zone.Clock)
                Highlight(room + clockLeft - V.S(5), y - V.S(2), room + clockLeft + w + V.S(5), y + t.Height + d.Height + V.S(2), 9 * V.Scale, 0.14, 1);
            Write(t, cx - t.Width / 2.0, y, text);
            Write(d, cx - d.Width / 2.0, y + t.Height, skin?.Palette.Dim ?? text);
        }
        UpdateTip(items);
        _last = moving ? now : 0;
        return moving;
    }

    private void UpdateTip(List<TrayItem> items)
    {
        Tip = null;
        switch (_hover.Zone)
        {
            case Zone.Icon:
            {
                int i = items.FindIndex(x => x.Key == _hover.Key);
                if (i < 0) return;
                var lines = (items[i].Tip.Length > 0 ? items[i].Tip : Path.GetFileNameWithoutExtension(items[i].Process))
                    .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length > 0) Tip = new DockTipInfo(lines[0], lines[1..], OriginX + IconCenter(i, items.Count).X, V.PanelTop);
                break;
            }
            case Zone.Status:
            {
                var s = V.Data.System;
                var lines = new List<string> { s.Volume < 0 ? L.T("No sound device") : s.Muted ? L.T("Sound off") : L.F("Volume: {0}%", s.Volume) };
                if (s.Battery >= 0) lines.Add(L.F("Battery: {0}%", s.Battery));
                var network = L.T(s.Network switch
                {
                    NetworkKind.None => "Not connected",
                    NetworkKind.WiFi => "Wi-Fi",
                    NetworkKind.Ethernet => "Ethernet",
                    _ => "Connected",
                });
                Tip = new DockTipInfo(network, lines, OriginX + V.ShadowRoom + StatusLeft + Glyphs().Count * GlyphStep / 2.0, V.PanelTop);
                break;
            }
            case Zone.Clock:
                Tip = new DockTipInfo(DateTime.Now.ToString("D", CultureInfo.CurrentCulture), Array.Empty<string>(),
                    OriginX + V.ShadowRoom + ClockLeft + ClockWidth / 2.0, V.PanelTop);
                break;
        }
    }

    // =====================================================================================
    // Mouse
    // =====================================================================================

    private (Zone, string?) At(int x, int y)
    {
        double lx = x - OriginX, ly = y - OriginY;
        var items = Items;
        double best = double.MaxValue;
        string? key = null;
        for (int i = 0; i < items.Count; i++)
        {
            var (cx, cy) = IconCenter(i, items.Count);
            // Columns are strict; vertically the closest row wins, so there are no dead spots.
            if (Math.Abs(lx - cx) > Cell / 2.0 || Math.Abs(ly - cy) >= best) continue;
            best = Math.Abs(ly - cy);
            key = items[i].Key;
        }
        if (key != null) return (Zone.Icon, key);
        double inPanel = lx - V.ShadowRoom;
        if (ShowClock && inPanel >= ClockLeft - SectionGap / 2.0) return (Zone.Clock, null);
        return inPanel >= StatusLeft - SectionGap / 2.0 ? (Zone.Status, null) : (Zone.None, null);
    }

    private TrayItem? Item(string? key) => key == null ? null : V.Data.Tray.FirstOrDefault(i => i.Key == key);

    protected override void OnMove(int x, int y)
    {
        var at = At(x, y);
        // Programs show their own pop-ups and tooltips when the mouse moves over their icon.
        if (at.Item1 == Zone.Icon) Item(at.Item2)?.Notify(C.WM_MOUSEMOVE, x, y);
        if (at == _hover) return;
        _hover = at;
        Refresh();
    }

    protected override void OnLeave()
    {
        _hover = default;
        Refresh();
    }

    protected override void OnButton(uint msg, int x, int y)
    {
        var (zone, key) = At(x, y);
        var act = V.Data.Actions;
        switch (zone)
        {
            case Zone.Icon:
                Item(key)?.Notify(msg, x, y);
                break;
            case Zone.Status when msg == C.WM_LBUTTONUP: act?.OpenQuickSettings(); break;
            case Zone.Status when msg == C.WM_RBUTTONUP: act?.StatusMenu(x, y); break;
            case Zone.Clock when msg == C.WM_LBUTTONUP: act?.OpenCalendar(); break;
            default:
                if (msg == C.WM_RBUTTONUP) act?.DockMenu(x, y);
                break;
        }
    }

    protected override void OnWheel(int steps)
    {
        if (_hover.Zone == Zone.Status) V.Data.Actions?.ChangeVolume(steps);
    }

    /// <summary>The icons that are shown (diagnostics and tests).</summary>
    public IEnumerable<(TrayItem Item, Rect Rect)> Icons()
    {
        var items = Items;
        for (int i = 0; i < items.Count; i++)
        {
            var (cx, cy) = IconCenter(i, items.Count);
            yield return (items[i], Rect.FromSize(OriginX + (int)(cx - Cell / 2.0), OriginY + (int)(cy - Cell / 2.0), Cell, Cell));
        }
    }
}

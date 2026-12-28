using Mozaic.Core;
using Mozaic.Core.Neumorphism;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>
/// Start button, pinned and running programs. The icons grow under the mouse: every position u along the resting
/// panel moves to X(u) = u + ∫(s−1), where the scale s falls from the full magnification at the mouse to 1 at
/// the distance R like cos². So icons slide and grow continuously, and the point under the mouse stays put.
/// </summary>
internal sealed unsafe class AppsPanel : DockPanel
{
    private enum SlotKind { Start, App, Separator }

    private sealed class Slot(string key, SlotKind kind, DockApp? app)
    {
        public readonly string Key = key;
        public readonly SlotKind Kind = kind;
        public DockApp? App = app;
        /// <summary>0..1 while appearing, back to 0 while disappearing.</summary>
        public double Presence;
        public bool Leaving;
        public double From, To; // at rest, from the panel's left edge
        public double Left, Right, Top; // on screen, in the last frame
        public long HopStart;
        public bool WasUrgent;
    }

    private const double AppearMs = 200, HopMs = 520, LaunchHopLimitMs = 8000;

    private List<Slot> _slots = new();
    private bool _built;
    private double _centerX;
    private double _amount, _mouse; // magnification 0..1 and where it is centered
    private int _targetMouse;
    private bool _inside, _menuOpen;
    private Slot? _hover, _pressed;
    private long _last;
    private (double Left, double Right) _extent;
    private uint[] _wide = Array.Empty<uint>();
    private (int, int, int, int, GlassStyle, Backdrop?) _wideKey;

    public AppsPanel(DockView view) : base(view, "Mozaic dock") { }

    private double Pad => 9 * V.Scale;
    private double IconSlot => V.IconSize * 1.16;
    private double SeparatorSlot => 15 * V.Scale;
    private double Extra => Math.Max(0, V.Data.Dock.Magnify / 100.0 - 1);
    private double Reach => 2.7 * IconSlot;

    private double FullWidth(Slot s) => s.Kind == SlotKind.Separator ? SeparatorSlot : IconSlot;

    public override double RestWidth => WidthFor(V.IconSize, Wanted());

    /// <summary>Width of the panel at another icon size (to find one that fits the monitor).</summary>
    public double WidthFor(int iconSize) => WidthFor(iconSize, Wanted());

    private double WidthFor(int iconSize, List<(string, SlotKind Kind, DockApp?)> slots) =>
        2 * Pad + slots.Sum(s => s.Kind == SlotKind.Separator ? SeparatorSlot : iconSize * 1.16);

    /// <summary>How far the panel grows to one side at most.</summary>
    public double MaxGrowth => Extra * Reach / 2;

    public override (double Left, double Right) Extent => _extent.Right > _extent.Left ? _extent : (Left, Left + RestWidth);

    public bool HasSlots => Wanted().Count > 0;

    private List<(string Key, SlotKind Kind, DockApp? App)> Wanted()
    {
        var list = new List<(string, SlotKind, DockApp?)>();
        var dock = V.Data.Dock;
        if (dock.Groups.Contains("start")) list.Add(("start", SlotKind.Start, null));
        if (!dock.Groups.Contains("apps")) return list;
        var pinned = V.Data.Apps.Where(a => a.Pinned).ToList();
        var running = V.Data.Apps.Where(a => !a.Pinned).ToList();
        if (list.Count > 0 && pinned.Count + running.Count > 0) list.Add(("|1", SlotKind.Separator, null));
        foreach (var a in pinned) list.Add((a.Key, SlotKind.App, a));
        if (pinned.Count > 0 && running.Count > 0) list.Add(("|2", SlotKind.Separator, null));
        foreach (var a in running) list.Add((a.Key, SlotKind.App, a));
        return list;
    }

    /// <summary>Takes over the current programs; new ones grow into place and removed ones shrink away.</summary>
    public void Sync()
    {
        var old = _slots;
        var next = new List<Slot>();
        foreach (var (key, kind, app) in Wanted())
        {
            var slot = old.Find(s => s.Key == key) ?? new Slot(key, kind, app) { Presence = _built ? 0 : 1 };
            slot.App = app;
            slot.Leaving = false;
            next.Add(slot);
        }
        for (int i = 0; i < old.Count; i++)
        {
            if (next.Contains(old[i]) || old[i].Presence <= 0) continue;
            old[i].Leaving = true;
            // Shrinks where it was: after its old neighbor.
            int at = i == 0 ? 0 : next.IndexOf(old[i - 1]) + 1;
            next.Insert(at, old[i]);
        }
        _slots = next;
        _built = true;
        Refresh();
    }

    private static double Ease(double t) => t * t * (3 - 2 * t);

    protected override bool Render(long now)
    {
        double dt = _last == 0 ? 16 : Math.Clamp(now - _last, 1, 50);
        bool moving = false;

        foreach (var s in _slots)
        {
            double goal = s.Leaving ? 0 : 1;
            if (s.Presence != goal)
            {
                s.Presence = goal > s.Presence ? Math.Min(1, s.Presence + dt / AppearMs) : Math.Max(0, s.Presence - dt / AppearMs);
                moving = true;
            }
        }
        _slots.RemoveAll(s => s.Leaving && s.Presence <= 0);

        double amountGoal = (_inside || _menuOpen) && Extra > 0 ? 1 : 0;
        if (_amount < 0.02) _mouse = _targetMouse;
        _amount += (amountGoal - _amount) * (1 - Math.Exp(-dt / 55));
        if (Math.Abs(amountGoal - _amount) < 0.004) _amount = amountGoal;
        else moving = true;
        _mouse += (_targetMouse - _mouse) * (1 - Math.Exp(-dt / 28));
        if (Math.Abs(_targetMouse - _mouse) < 0.3) _mouse = _targetMouse;
        else if (_amount > 0) moving = true;

        // Resting positions.
        double u = Pad;
        foreach (var s in _slots)
        {
            s.From = u;
            u += FullWidth(s) * Ease(s.Presence);
            s.To = u;
        }
        double width = u + Pad;
        _centerX = Left + RestWidth / 2;
        double rest = _centerX - width / 2;
        double um = Math.Clamp(_mouse - rest, 0, width), reach = Reach, extra = Extra * _amount;
        double X(double pos)
        {
            double d = Math.Clamp(pos - um, -reach, reach);
            return rest + pos + extra * (d / 2 + reach / (2 * Math.PI) * Math.Sin(Math.PI * d / reach));
        }

        // The surface has room for the largest magnification and for a hop.
        double maxWidth = 2 * Pad + _slots.Sum(FullWidth);
        int side = V.ShadowRoom + (int)Math.Ceiling(MaxGrowth) + 2;
        int w = (int)Math.Ceiling(Math.Max(maxWidth, RestWidth)) + 2 * side;
        OriginX = (int)Math.Floor(_centerX) - w / 2;
        int hop = (int)(V.IconSize * 0.42);
        OriginY = Math.Min(V.PanelTop - V.ShadowRoom, V.Baseline - (int)Math.Ceiling(V.IconSize * (1 + Extra)) - hop - V.S(3));
        int h = V.Area.Bottom - OriginY;
        Surface.Resize(w, h);

        double left = X(0) - OriginX, right = X(width) - OriginX;
        _extent = (X(0), X(width));
        double top = V.PanelTop - OriginY, bottom = V.PanelBottom - OriginY;
        var skin = V.Data.Skin;
        if (skin != null)
        {
            // The panel is raised; the icons lie in a trough in it.
            double edge = 4 * V.Scale;
            Surface.Clear();
            Neu.Panel(Surface, left, top, right, bottom, V.SoftRadius, V.SoftDepth, skin, !skin.Desk);
            Neu.Shape(Surface, left + edge, top + edge, right - edge, bottom - edge, Math.Max(0, V.SoftRadius - edge), -1, V.SoftDepth * 0.7, skin);
        }
        else
        {
            DrawBackground(left, right, _centerX - OriginX, RestWidth / 2);
            Glass.Light(Surface, left, top, right, bottom, _mouse - OriginX, _amount, V.Scale);
        }

        double baseline = V.Baseline - OriginY;
        var colors = V.Data.Dock.Colors;
        foreach (var s in _slots)
        {
            s.Left = X(s.From);
            s.Right = X(s.To);
            double cx = (s.Left + s.Right) / 2 - OriginX, shown = Ease(s.Presence);
            if (s.Kind == SlotKind.Separator)
            {
                if (skin != null) Neu.Groove(Surface, cx - V.Scale, top + 13 * V.Scale, bottom - 13 * V.Scale, skin, V.Scale);
                else Glass.Groove(Surface, cx - V.Scale, top + 10 * V.Scale, bottom - 10 * V.Scale, V.Scale);
                s.Top = V.PanelTop;
                continue;
            }
            double scale = s.To > s.From ? (s.Right - s.Left) / FullWidth(s) : 0;
            double size = V.IconSize * scale;
            double lift = Hop(s, now, ref moving) * V.IconSize * 0.42;
            double y = baseline - size - lift;
            s.Top = OriginY + y;
            if (size < 2) continue;

            var app = s.App;
            if (app is { Active: true })
            {
                double pad = 4 * V.Scale;
                if (skin != null)
                    // The active program rises out of the trough.
                    Neu.Shape(Surface, cx - V.IconSize / 2.0 - pad * 0.5, top + 6.5 * V.Scale, cx + V.IconSize / 2.0 + pad * 0.5, bottom - 6.5 * V.Scale,
                        Math.Max(4 * V.Scale, V.SoftRadius - 9 * V.Scale), shown, 3 * V.Scale, skin, NeuPalette.Mix(skin.Palette.Floor, skin.Palette.Base, shown));
                else
                    Glass.Pill(Surface, cx - V.IconSize / 2.0 - pad, top + 5 * V.Scale, cx + V.IconSize / 2.0 + pad, bottom - 4 * V.Scale,
                        11 * V.Scale, 0xFFFFFF, 0.13 * shown);
            }
            var icon = s.Kind == SlotKind.Start ? V.Data.StartIcon : app?.Icon ?? Placeholder(app?.Name ?? "?");
            double opacity = shown * (_pressed == s ? 0.7 : 1);
            icon.Draw(Surface, cx - size / 2, y, size, opacity);
            if (skin != null)
            {
                if (app is not { Windows.Count: > 0 }) continue;
                var p = skin.Palette;
                double half = (app.Active ? 9 : app.Windows.Count > 1 ? 5 : 2) * V.Scale, thick = 1.6 * V.Scale, cy = bottom - 9.5 * V.Scale;
                Glass.Pill(Surface, cx - half - thick, cy - thick, cx + half + thick, cy + thick, thick, app.Urgent ? p.Urgent : app.Active ? p.Accent : p.Dim, shown);
                continue;
            }
            // Its reflection in the glass below.
            double depth = bottom - baseline - V.Scale;
            icon.Draw(Surface, cx - size / 2, baseline + lift * 0.5 + V.Scale, size, 0.45 * shown, flip: true, fadeHeight: depth, clipBottom: (int)bottom - 1);
            if (app is { Windows.Count: > 0 })
            {
                double lampWidth = (app.Active ? 18 : app.Windows.Count > 1 ? 11 : 5) * V.Scale;
                Glass.Lamp(Surface, cx, bottom - 5 * V.Scale, lampWidth, 3 * V.Scale, app.Urgent ? colors.Urgent : colors.Indicator,
                    (app.Active || app.Urgent ? 1 : 0.8) * shown, V.Scale);
            }
        }

        // The dock keeps the mouse between the icons, above them where they stick out, and down to the screen edge.
        Touchable((int)left, (int)top, (int)right, h);
        if (_amount > 0)
            foreach (var s in _slots)
                if (s.Top < V.PanelTop) Touchable((int)(s.Left - OriginX), (int)(s.Top - OriginY), (int)Math.Ceiling(s.Right - OriginX), (int)top + 1);

        UpdateTip();
        _last = moving ? now : 0;
        return moving;
    }

    /// <summary>0..1: how high the icon is off the ground. It hops while its program starts, and twice when it wants attention.</summary>
    private static double Hop(Slot s, long now, ref bool moving)
    {
        var app = s.App;
        if (app == null) return 0;
        bool launching = app.LaunchedAt != 0 && now - app.LaunchedAt < LaunchHopLimitMs;
        bool attention = app.Urgent && !s.WasUrgent;
        s.WasUrgent = app.Urgent;
        if ((launching || attention) && s.HopStart == 0) s.HopStart = now;
        if (s.HopStart == 0) return 0;
        double t = (now - s.HopStart) / HopMs;
        // It always comes down before it stops.
        if (!launching && t >= (app.Urgent ? 2 : 1) && t - Math.Floor(t) < 0.12)
        {
            s.HopStart = 0;
            return 0;
        }
        moving = true;
        return Math.Abs(Math.Sin(Math.PI * t));
    }

    /// <summary>
    /// The glass, quickly: its middle part looks the same however wide the panel is, so it is drawn once (without
    /// ends) and copied; only the two round ends are drawn for every frame.
    /// </summary>
    private void DrawBackground(double left, double right, double arcCenter, double arcHalf)
    {
        int w = Surface.Width, h = Surface.Height;
        double top = V.PanelTop - OriginY, bottom = V.PanelBottom - OriginY;
        var style = V.Style;
        var key = (w, h, OriginX, (int)Math.Round(arcHalf), style, V.Backdrop);
        if (key != _wideKey || _wide.Length != w * h)
        {
            _wideKey = key;
            Surface.Clear();
            Glass.Panel(Surface, -1000, top, w + 1000, bottom, style, V.Backdrop, OriginX, OriginY, arcCenter, arcHalf);
            _wide = new Span<uint>(Surface.Bits, w * h).ToArray();
        }
        int end = (int)Math.Ceiling(style.Radius) + 2;
        int from = Math.Clamp((int)Math.Ceiling(left) + end, 0, w), to = Math.Clamp((int)Math.Floor(right) - end, from, w);
        Surface.Clear();
        fixed (uint* wide = _wide)
        {
            for (int y = Math.Max(0, (int)top - V.ShadowRoom - 1); y < h; y++)
                new ReadOnlySpan<uint>(wide + y * w + from, to - from).CopyTo(new Span<uint>(Surface.Bits + y * w + from, to - from));
        }
        Glass.Panel(Surface, left, top, right, bottom, style, V.Backdrop, OriginX, OriginY, arcCenter, arcHalf, 0, from);
        Glass.Panel(Surface, left, top, right, bottom, style, V.Backdrop, OriginX, OriginY, arcCenter, arcHalf, to, w);
    }

    private static readonly Dictionary<string, PixelImage> s_placeholders = new();

    /// <summary>A tile with the first letter, for programs without an icon (or until it is loaded).</summary>
    private static PixelImage Placeholder(string name)
    {
        var letter = name.Length > 0 ? name[..1].ToUpperInvariant() : "?";
        if (s_placeholders.TryGetValue(letter, out var p)) return p;
        const int size = 128;
        using var s = new LayeredSurface();
        s.Resize(size, size);
        s.Clear();
        Glass.Pill(s, 10, 10, size - 10, size - 10, 26, 0x51627C, 1);
        Glass.Pill(s, 10, 10, size - 10, size / 2, 26, 0xFFFFFF, 0.13);
        var text = TextMask.Get(letter, Fonts.Get("Segoe UI", 48, 96, C.FW_SEMIBOLD));
        text.Draw(s, (size - text.Width) / 2.0, (size - text.Height) / 2.0, 0xFFFFFF);
        return s_placeholders[letter] = PixelImage.FromPixels(size, new Span<uint>(s.Bits, size * size).ToArray());
    }

    // =====================================================================================
    // Mouse
    // =====================================================================================

    private Slot? SlotAt(int x) => _slots.Find(s => !s.Leaving && x >= s.Left && x < s.Right && s.Kind != SlotKind.Separator);

    private void UpdateTip()
    {
        _hover = _inside && !_menuOpen ? SlotAt(_targetMouse) : null;
        if (_hover == null)
        {
            Tip = null;
            return;
        }
        string title = _hover.Kind == SlotKind.Start ? "Start" : _hover.App!.Name;
        var lines = new List<string>();
        if (_hover.App is { Windows.Count: > 0 } app)
        {
            const int most = 6;
            foreach (var hwnd in app.Windows.Take(most))
            {
                var t = WindowQuery.Title(hwnd);
                if (t.Length > 0 && t != title) lines.Add((app.Windows.Count > 1 ? "• " : "") + t);
            }
            if (app.Windows.Count > most) lines.Add("…");
        }
        Tip = new DockTipInfo(title, lines, (_hover.Left + _hover.Right) / 2, Math.Min(_hover.Top, V.PanelTop));
    }

    /// <summary>Puts the mouse somewhere at once (for --render-dock).</summary>
    public void Preview(int x)
    {
        _inside = true;
        _targetMouse = x;
        _mouse = x;
        _amount = Extra > 0 ? 1 : 0;
        Refresh();
    }

    protected override void OnMove(int x, int y)
    {
        _inside = true;
        _targetMouse = x;
        Refresh();
    }

    protected override void OnLeave()
    {
        _inside = false;
        _pressed = null;
        Refresh();
    }

    protected override void OnButton(uint msg, int x, int y)
    {
        var slot = SlotAt(x);
        var act = V.Data.Actions;
        switch (msg)
        {
            case C.WM_LBUTTONDOWN or C.WM_LBUTTONDBLCLK or C.WM_MBUTTONDOWN:
                _pressed = slot;
                break;
            case C.WM_LBUTTONUP or C.WM_MBUTTONUP:
            {
                bool click = slot != null && slot == _pressed;
                _pressed = null;
                if (!click) break;
                if (slot!.Kind == SlotKind.Start) act?.OpenStart(contextMenu: false);
                else act?.Click(slot.App!, newInstance: msg == C.WM_MBUTTONUP);
                break;
            }
            case C.WM_RBUTTONUP:
                // The icon stays large while its menu is open.
                _menuOpen = slot is { Kind: SlotKind.App };
                Refresh();
                if (slot == null) act?.DockMenu(x, y);
                else if (slot.Kind == SlotKind.Start) act?.OpenStart(contextMenu: true);
                else act?.AppMenu(slot.App!, x, y);
                _menuOpen = false;
                break;
        }
        Refresh();
    }

    /// <summary>Where the icons are now: key and screen rectangle (diagnostics and tests).</summary>
    public IEnumerable<(string Key, Rect Rect)> Icons() =>
        _slots.Where(s => s.Kind != SlotKind.Separator && !s.Leaving)
            .Select(s => (s.Key, new Rect((int)s.Left, (int)s.Top, (int)s.Right, V.PanelBottom)));
}

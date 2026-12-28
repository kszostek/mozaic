using Mozaic.Core;
using Mozaic.Core.Config;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>Keeps one title-bar window per visible tabbed/stacked container, and per window when title bars are on.</summary>
internal sealed class TabBarPool(WindowManager wm)
{
    private readonly Dictionary<Node, TabBarWindow> _active = new();
    private readonly Stack<TabBarWindow> _free = new();

    public void Update(List<TabBarInfo> infos)
    {
        var seen = new HashSet<Node>();
        foreach (var info in infos)
        {
            seen.Add(info.Container);
            if (!_active.TryGetValue(info.Container, out var tb))
            {
                tb = _free.Count > 0 ? _free.Pop() : new TabBarWindow(wm);
                _active[info.Container] = tb;
            }
            tb.Set(info);
        }
        foreach (var key in _active.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            var tb = _active[key];
            _active.Remove(key);
            tb.HideBar();
            _free.Push(tb);
        }
    }

    public void InvalidateAll()
    {
        foreach (var tb in _active.Values) tb.Redraw();
    }

    /// <summary>The bars that can be shown (they lie on the plates of the neumorphic skin).</summary>
    public IEnumerable<IStacked> Stacked() => _active.Values.Where(t => t.HasContent);

    public void HideAll() => Update(new List<TabBarInfo>());

    public void DestroyAll()
    {
        foreach (var tb in _active.Values.Concat(_free)) tb.Destroy();
        _active.Clear();
        _free.Clear();
    }
}

/// <summary>
/// The tabs of a tabbed/stacked container, or the title bar of one window: rounded (titlebar_radius), with the
/// application's icon (titlebar_icons) and buttons that act on the tile (titlebar_buttons). A layered window with
/// per-pixel alpha, so the rounded corners are smooth and the space around them is click-through.
/// </summary>
internal sealed class TabBarWindow : Win32Window, IStacked
{
    private readonly record struct Hit(Rect Rect, Node Target, string? Button);

    private readonly WindowManager _wm;
    private readonly LayeredSurface _surface = new();
    private readonly List<Hit> _hits = new();
    private TabBarInfo _info;
    private bool _visible, _wanted, _queued, _tracking, _rendered;
    private (Node? Target, string? Button) _hover, _pressed;

    public TabBarWindow(WindowManager wm)
    {
        _wm = wm;
        Create(C.WS_EX_TOOLWINDOW | C.WS_EX_NOACTIVATE | C.WS_EX_LAYERED, C.WS_POPUP, "Mozaic tabs", new Rect(0, 0, 1, 1));
    }

    public bool HasContent => _rendered;

    public bool NeedsShow
    {
        get => _rendered && !_visible;
        set => _visible = !value;
    }

    public override (LayeredSurface Pixels, int X, int Y)? Picture => _rendered ? (_surface, _info.Rect.Left, _info.Rect.Top) : null;

    public void Set(TabBarInfo info)
    {
        _info = info;
        _wanted = true;
        Redraw();
    }

    public void HideBar()
    {
        _wanted = _rendered = false;
        _hover = _pressed = default;
        if (!_visible) return;
        _visible = false;
        User32.ShowWindow(Handle, C.SW_HIDE);
    }

    /// <summary>Renders once the current message is done (many updates in a row cost one render).</summary>
    public void Redraw()
    {
        if (_queued) return;
        _queued = true;
        Dispatcher.Post(() =>
        {
            _queued = false;
            if (_wanted && IsAlive) Render();
        });
    }

    private static string Label(Node n)
    {
        if (n.Kind == NodeKind.Window)
        {
            if (n.Title.Length > 0) return n.Title;
            return n.Tag is ManagedWindow mw ? Path.GetFileNameWithoutExtension(mw.ProcessName) : "";
        }
        string l = n.Layout switch
        {
            LayoutKind.SplitH => "H",
            LayoutKind.SplitV => "V",
            LayoutKind.Tabbed => "T",
            _ => "S",
        };
        var inner = n.Children.Select(c => c.Kind == NodeKind.Window && c.Tag is ManagedWindow m
            ? Path.GetFileNameWithoutExtension(m.ProcessName)
            : Label(c));
        return l + "[" + string.Join(" ", inner) + "]";
    }

    private static uint Blend(uint a, uint b, double t)
    {
        uint Ch(int s) => (uint)Math.Round(((a >> s) & 0xFF) * (1 - t) + ((b >> s) & 0xFF) * t);
        return (Ch(16) << 16) | (Ch(8) << 8) | Ch(0);
    }

    private unsafe void Render()
    {
        var r = _info.Rect;
        var con = _info.Container;
        var output = Tree.OutputOf(con);
        if (output == null || r.Width <= 0 || r.Height <= 0) return;
        var tabs = _info.IsWindowTitle ? new List<Node> { con } : con.Children.ToList();
        if (tabs.Count == 0) return;

        if (_wm.Skin is { } skin)
        {
            RenderSoft(skin, tabs, output);
            _surface.Present(Handle, r.Left, r.Top);
            _rendered = true;
            if (!_visible) _wm.QueueRestack(); // shown at its place above the plates
            return;
        }

        var cfg = _wm.Config;
        double s = output.Dpi / 96.0;
        int S(double v) => (int)Math.Round(v * s);
        int radius = S(cfg.TitleBarRadius);
        int spacing = radius > 0 ? Math.Max(1, S(2)) : 0;
        int pad = S(6);
        var tree = _wm.Tree;
        var focused = tree.Focused;
        var active = _info.IsWindowTitle ? con : con.FocusStack.FirstOrDefault(n => !n.InFloating);

        _surface.Resize(r.Width, r.Height);
        _surface.Clear();
        _hits.Clear();
        var shapes = new List<(Rect Rect, uint Border)>();
        using (var c = Canvas.Direct(_surface.Hdc, r.Width, r.Height))
        {
            c.SetFont(Fonts.Get(cfg.Font.Family, cfg.Font.Size, output.Dpi));
            for (int i = 0; i < tabs.Count; i++)
            {
                var child = tabs[i];
                int gap = i < tabs.Count - 1 ? spacing : 0;
                Rect tr = _info.Stacked
                    ? new Rect(0, i * _info.RowHeight, r.Width, Math.Min(r.Height, (i + 1) * _info.RowHeight) - gap)
                    : new Rect(r.Width * i / tabs.Count, 0, r.Width * (i + 1) / tabs.Count - gap, r.Height);
                if (tr.Width <= 0 || tr.Height <= 0) continue;
                // Focused: the focus is this tab (or inside it), or a parent container containing this whole bar.
                bool isFocused = focused != null &&
                                 (focused == child || Tree.IsAncestor(child, focused) ||
                                  (focused.Kind != NodeKind.Window && Tree.IsAncestor(focused, child)));
                bool urgent = Tree.WindowsIn(child).Any(w => w.Urgent);
                ClientColor cc = urgent ? cfg.Urgent
                    : isFocused ? cfg.Focused
                    : child == active ? cfg.FocusedInactive
                    : cfg.Unfocused;
                c.Fill(tr, cc.Background);
                int x = tr.Left + pad;

                var window = child.Kind == NodeKind.Window ? child : Tree.DescendFocused(child);
                if (cfg.TitleBarIcons && window.Tag is ManagedWindow mw && tr.Width > S(60))
                {
                    int iconSize = Math.Min(S(16), tr.Height - S(6));
                    var icon = IconCache.Get(mw);
                    if (icon != 0 && iconSize >= 8)
                    {
                        IconCache.Draw(c.Hdc, icon, x, tr.Top + (tr.Height - iconSize) / 2, iconSize);
                        x += iconSize + S(6);
                    }
                }

                int right = tr.Right - S(3);
                if (child == active && window.Kind == NodeKind.Window && cfg.TitleBarButtons.Count > 0)
                {
                    int size = Math.Min(tr.Height - S(4), S(26));
                    int bw = size + S(6);
                    if (tr.Width - (x - tr.Left) > cfg.TitleBarButtons.Count * bw + S(60))
                    {
                        for (int b = cfg.TitleBarButtons.Count - 1; b >= 0; b--)
                        {
                            string name = cfg.TitleBarButtons[b];
                            var br = new Rect(right - bw, tr.Top + (tr.Height - size) / 2, right, tr.Top + (tr.Height - size) / 2 + size);
                            DrawButton(c, name, br, window, cc, _hover.Target == window && _hover.Button == name, s);
                            _hits.Add(new Hit(br, window, name));
                            right = br.Left;
                        }
                        right -= S(4);
                    }
                }
                c.Text(Label(child), new Rect(x, tr.Top, right, tr.Bottom), cc.Text, C.DT_LEFT);
                _hits.Add(new Hit(tr, child, null));
                shapes.Add((tr, cc.Border));
            }
        }
        double borderWidth = Math.Max(1, s);
        foreach (var (rect, border) in shapes) _surface.ApplyRoundRect(rect, radius, border, borderWidth);
        _surface.Present(Handle, r.Left, r.Top);
        _rendered = true;
        if (!_visible)
        {
            User32.SetWindowPos(Handle, C.HWND_TOP, 0, 0, 0, 0, C.SWP_NOMOVE | C.SWP_NOSIZE | C.SWP_NOACTIVATE | C.SWP_SHOWWINDOW);
            _visible = true;
        }
    }

    /// <summary>
    /// The neumorphic look: a window's title is written straight on its plate; tabs lie in a recess, out of which
    /// the active one rises. The buttons of the active window are raised and give way when they are pressed.
    /// </summary>
    private unsafe void RenderSoft(NeuSkin skin, List<Node> tabs, Node output)
    {
        var r = _info.Rect;
        var con = _info.Container;
        var cfg = _wm.Config;
        var p = skin.Palette;
        double s = output.Dpi / 96.0;
        int S(double v) => (int)Math.Round(v * s);
        bool single = _info.IsWindowTitle;
        int inset = single ? 0 : S(3);
        double radius = cfg.TitleBarRadius * s, depth = Math.Min(skin.Depth, 5) * 0.6 * s;
        var focused = _wm.Tree.Focused;
        var active = single ? con : con.FocusStack.FirstOrDefault(n => !n.InFloating);

        _surface.Resize(r.Width, r.Height);
        // The plate shows through; the faintest possible color keeps the clicks here.
        new Span<uint>(_surface.Bits, r.Width * r.Height).Fill(0x01000000);
        _hits.Clear();
        if (!single) Neu.Shape(_surface, new Rect(0, 0, r.Width, r.Height), radius + inset, -1, depth, skin);
        for (int i = 0; i < tabs.Count; i++)
        {
            var child = tabs[i];
            Rect tr = _info.Stacked
                ? new Rect(0, i * _info.RowHeight, r.Width, Math.Min(r.Height, (i + 1) * _info.RowHeight))
                : new Rect(r.Width * i / tabs.Count, 0, r.Width * (i + 1) / tabs.Count, r.Height);
            if (tr.Width <= 2 * inset || tr.Height <= 2 * inset) continue;
            bool isFocused = focused != null &&
                             (focused == child || Tree.IsAncestor(child, focused) ||
                              (focused.Kind != NodeKind.Window && Tree.IsAncestor(focused, child)));
            bool urgent = Tree.WindowsIn(child).Any(w => w.Urgent), on = child == active;
            if (!single && on) Neu.Shape(_surface, tr.Inset(inset), radius, isFocused ? 1 : 0.6, depth, skin);
            uint color = urgent ? p.Urgent : isFocused ? single ? p.Text : p.AccentText : on && !single ? p.Text : p.Dim;
            int x = tr.Left + (single ? S(4) : inset + S(8));

            var window = child.Kind == NodeKind.Window ? child : Tree.DescendFocused(child);
            if (cfg.TitleBarIcons && window.Tag is ManagedWindow mw && tr.Width > S(60))
            {
                int iconSize = Math.Min(S(18), tr.Height - 2 * inset - S(6));
                if (iconSize >= 8 && IconCache.Image(mw) is { } icon)
                {
                    icon.Draw(_surface, x, tr.Top + (tr.Height - iconSize) / 2.0, iconSize, isFocused || on ? 1 : 0.7);
                    x += iconSize + S(8);
                }
            }

            int right = tr.Right - (single ? S(2) : inset + S(6));
            if (on && window.Kind == NodeKind.Window && cfg.TitleBarButtons.Count > 0)
            {
                int size = Math.Min(tr.Height - 2 * inset - S(single ? 10 : 7), S(24)), gap = S(7);
                if (size >= 8 && tr.Width - (x - tr.Left) > cfg.TitleBarButtons.Count * (size + gap) + S(60))
                {
                    int top = tr.Top + (tr.Height - size) / 2;
                    for (int b = cfg.TitleBarButtons.Count - 1; b >= 0; b--)
                    {
                        string name = cfg.TitleBarButtons[b];
                        var br = new Rect(right - size, top, right, top + size);
                        bool hover = _hover.Target == window && _hover.Button == name, pressed = hover && _pressed.Target == window && _pressed.Button == name;
                        double height = pressed ? -1 : hover ? 1 : isFocused ? 0.8 : 0;
                        if (height != 0) Neu.Shape(_surface, br, Math.Min(radius, size * 0.4), height, depth, skin, curve: 0.5);
                        uint ink = hover ? name == "close" ? p.Urgent : p.AccentText : isFocused ? p.Text : p.Dim;
                        DrawSoftIcon(name, br, window, ink, s);
                        _hits.Add(new Hit(new Rect(br.Left - gap / 2, tr.Top, br.Right + gap - gap / 2, tr.Bottom), window, name));
                        right = br.Left - gap;
                    }
                }
            }
            var font = Fonts.Get(cfg.Font.Family, cfg.Font.Size, output.Dpi, isFocused ? C.FW_SEMIBOLD : C.FW_NORMAL);
            int room = right - S(4) - x;
            if (room > S(8))
            {
                var text = TextMask.Get(Label(child).ReplaceLineEndings(" "), font, room);
                text.Draw(_surface, x, tr.Top + (tr.Height - text.Height) / 2.0, color);
            }
            _hits.Add(new Hit(tr, child, null));
        }
    }

    /// <summary>The same icons as <see cref="DrawButton"/>, with smooth lines.</summary>
    private void DrawSoftIcon(string name, Rect r, Node window, uint color, double s)
    {
        double g = Math.Max(6, Math.Min(10 * s, r.Width * 0.5)), w = 1.35 * s;
        double x0 = r.Left + (r.Width - g) / 2, y0 = r.Top + (r.Height - g) / 2, x1 = x0 + g, y1 = y0 + g;
        double mx = (x0 + x1) / 2, my = (y0 + y1) / 2;
        void Line(double ax, double ay, double bx, double by) => Neu.Line(_surface, ax, ay, bx, by, w, color);
        void Box(double l, double t, double rr, double b)
        {
            Line(l, t, rr, t);
            Line(rr, t, rr, b);
            Line(rr, b, l, b);
            Line(l, b, l, t);
        }
        switch (name)
        {
            case "split":
                Box(x0, y0, x1, y1);
                if (window.Parent?.Orientation == Orientation.Vertical) Line(x0, my, x1, my);
                else Line(mx, y0, mx, y1);
                break;
            case "layout":
                Box(x0, y0, x1, y1);
                Line(x0, y0 + g * 0.36, x1, y0 + g * 0.36);
                Line(mx, y0, mx, y0 + g * 0.36);
                break;
            case "floating":
                double o = g / 3;
                Box(x0 + o, y0, x1, y1 - o);
                Line(x0, y0 + o, x0, y1);
                Line(x0, y1, x1 - o, y1);
                break;
            case "fullscreen":
                double k = g / 3;
                Line(x0, y0, x0 + k, y0); Line(x0, y0, x0, y0 + k);
                Line(x1, y0, x1 - k, y0); Line(x1, y0, x1, y0 + k);
                Line(x0, y1, x0 + k, y1); Line(x0, y1, x0, y1 - k);
                Line(x1, y1, x1 - k, y1); Line(x1, y1, x1, y1 - k);
                break;
            case "close":
                Line(x0, y0, x1, y1);
                Line(x1, y0, x0, y1);
                break;
        }
    }

    /// <summary>Simple line icons, drawn with GDI so they are crisp at any scaling.</summary>
    private static void DrawButton(Canvas c, string name, Rect r, Node window, ClientColor cc, bool hover, double s)
    {
        uint fg = cc.Text;
        if (hover)
        {
            uint bg = name == "close" ? 0xC42B1Cu : Blend(cc.Background, cc.Text, 0.2);
            c.RoundRect(r, (int)Math.Round(4 * s), bg);
            if (name == "close") fg = 0xFFFFFF;
        }
        int pw = Math.Max(1, (int)Math.Round(1.2 * s));
        int g = Math.Max(6, (int)Math.Round(10 * s)) & ~1;
        int x0 = r.Left + (r.Width - g) / 2, y0 = r.Top + (r.Height - g) / 2, x1 = x0 + g, y1 = y0 + g;
        int mx = (x0 + x1) / 2, my = (y0 + y1) / 2;
        void Box(int l, int t, int rr, int b)
        {
            c.Line(l, t, rr, t, fg, pw);
            c.Line(rr, t, rr, b, fg, pw);
            c.Line(rr, b, l, b, fg, pw);
            c.Line(l, b, l, t, fg, pw);
        }
        switch (name)
        {
            case "split":
                // Where the next window opens: beside (vertical divider) or below (horizontal divider).
                Box(x0, y0, x1, y1);
                if (window.Parent?.Orientation == Orientation.Vertical) c.Line(x0, my, x1, my, fg, pw);
                else c.Line(mx, y0, mx, y1, fg, pw);
                break;
            case "layout":
                Box(x0, y0, x1, y1);
                c.Line(x0, y0 + g / 3, x1, y0 + g / 3, fg, pw);
                c.Line(x0 + g / 3, y0, x0 + g / 3, y0 + g / 3, fg, pw);
                c.Line(x0 + 2 * g / 3, y0, x0 + 2 * g / 3, y0 + g / 3, fg, pw);
                break;
            case "floating":
                int o = g / 3;
                Box(x0 + o, y0, x1, y1 - o);
                c.Line(x0, y0 + o, x0 + o, y0 + o, fg, pw);
                c.Line(x0, y0 + o, x0, y1, fg, pw);
                c.Line(x0, y1, x1 - o, y1, fg, pw);
                c.Line(x1 - o, y1, x1 - o, y1 - o, fg, pw);
                break;
            case "fullscreen":
                int k = g / 3;
                c.Line(x0, y0, x0 + k, y0, fg, pw); c.Line(x0, y0, x0, y0 + k, fg, pw);
                c.Line(x1, y0, x1 - k, y0, fg, pw); c.Line(x1, y0, x1, y0 + k, fg, pw);
                c.Line(x0, y1, x0 + k, y1, fg, pw); c.Line(x0, y1, x0, y1 - k, fg, pw);
                c.Line(x1, y1, x1 - k, y1, fg, pw); c.Line(x1, y1, x1, y1 - k, fg, pw);
                break;
            case "close":
                c.Line(x0, y0, x1 + 1, y1 + 1, fg, pw);
                c.Line(x1, y0, x0 - 1, y1 + 1, fg, pw);
                break;
        }
    }

    private Hit? HitAt(int x, int y)
    {
        foreach (var h in _hits)
            if (h.Button != null && h.Rect.Contains(x, y)) return h;
        foreach (var h in _hits)
            if (h.Button == null && h.Rect.Contains(x, y)) return h;
        return null;
    }

    private static string CommandFor(string button) => button switch
    {
        "split" => "split toggle",
        "layout" => "layout toggle all",
        "floating" => "floating toggle",
        "fullscreen" => "fullscreen toggle",
        "close" => "kill",
        _ => "nop",
    };

    protected override unsafe bool WndProc(uint msg, IntPtr wParam, IntPtr lParam, out IntPtr result)
    {
        if (NoActivate(msg, out result)) return true;
        int x = LoWord(lParam), y = HiWord(lParam);
        switch (msg)
        {
            case C.WM_MOUSEMOVE:
            {
                if (!_tracking)
                {
                    var tme = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = C.TME_LEAVE, hwndTrack = Handle };
                    _tracking = User32.TrackMouseEvent(&tme);
                }
                var h = HitAt(x, y);
                var hover = h is { Button: not null } hb ? (hb.Target, hb.Button) : default((Node?, string?));
                if (hover != _hover)
                {
                    _hover = hover;
                    Redraw();
                }
                return true;
            }
            case C.WM_MOUSELEAVE:
                _tracking = false;
                if (_hover != default((Node?, string?)))
                {
                    _hover = default;
                    Redraw();
                }
                return true;
            case C.WM_LBUTTONDOWN:
            {
                var h = HitAt(x, y);
                if (h is not { } hit) return true;
                if (hit.Button != null)
                {
                    _pressed = (hit.Target, hit.Button);
                    Redraw();
                }
                else if (hit.Target.Parent != null)
                {
                    _wm.Tree.Focus(Tree.DescendFocused(hit.Target));
                    _wm.RequestFocusSync(false);
                }
                return true;
            }
            case C.WM_LBUTTONUP:
            {
                var pressed = _pressed;
                _pressed = default;
                if (pressed != default((Node?, string?))) Redraw();
                if (HitAt(x, y) is { Button: not null } hit && hit.Target == pressed.Target && hit.Button == pressed.Button)
                    _wm.RunTileCommand(hit.Target, CommandFor(hit.Button));
                return true;
            }
            case C.WM_MBUTTONUP:
                if (HitAt(x, y) is { } m)
                    foreach (var w in Tree.WindowsIn(m.Target)) WindowOps.Close(w.Handle);
                return true;
            case C.WM_MOUSEWHEEL:
            {
                var con = _info.Container;
                if (_info.IsWindowTitle) return true;
                var activeTab = con.FocusStack.FirstOrDefault(n => !n.InFloating);
                if (activeTab == null || con.Children.Count < 2) return true;
                int i = con.Children.IndexOf(activeTab);
                int delta = HiWord(wParam);
                var next = con.Children[(i + (delta > 0 ? -1 : 1) + con.Children.Count) % con.Children.Count];
                _wm.Tree.Focus(Tree.DescendFocused(next));
                _wm.RequestFocusSync(false);
                return true;
            }
            case C.WM_DPICHANGED:
                result = 0;
                return true;
        }
        return false;
    }

    protected override void OnDestroyed() => _surface.Dispose();
}

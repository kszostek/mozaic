using Mozaic.Core;
using Mozaic.Core.Config;
using Mozaic.Core.Neumorphism;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>i3bar-style bar for one output: workspace buttons, binding mode, focused title and status blocks.</summary>
internal sealed class BarWindow : Win32Window
{
    private enum HitKind { Workspace, ConfigErrors, Paused, GameMode }

    private readonly WindowManager _wm;
    private readonly Node _output;
    private readonly List<(Rect Rect, HitKind Kind, string Arg)> _hits = new();
    private bool _shown = true;
    private readonly Dictionary<string, GraphPanel> _graphs = new(StringComparer.Ordinal);
    private readonly LayeredSurface _buffer = new();

    public BarWindow(WindowManager wm, Node output)
    {
        _wm = wm;
        _output = output;
        Create(C.WS_EX_TOOLWINDOW | C.WS_EX_NOACTIVATE, C.WS_POPUP | C.WS_CLIPCHILDREN, "Mozaic bar", wm.BarRect(output));
        User32.SetWindowPos(Handle, C.HWND_TOP, 0, 0, 0, 0, C.SWP_NOMOVE | C.SWP_NOSIZE | C.SWP_NOACTIVATE | C.SWP_SHOWWINDOW);
    }

    public void Reposition(Rect r)
    {
        User32.SetWindowPos(Handle, C.HWND_TOP, r.Left, r.Top, r.Width, r.Height,
            C.SWP_NOACTIVATE | (_shown ? C.SWP_SHOWWINDOW : 0));
        Invalidate();
    }

    public void SetShown(bool shown)
    {
        if (shown == _shown) return;
        _shown = shown;
        if (shown)
            User32.SetWindowPos(Handle, C.HWND_TOP, 0, 0, 0, 0, C.SWP_NOMOVE | C.SWP_NOSIZE | C.SWP_NOACTIVATE | C.SWP_SHOWWINDOW);
        else
            User32.ShowWindow(Handle, C.SW_HIDE);
    }

    private int S(double v) => (int)Math.Round(v * _output.Dpi / 96.0);

    /// <summary>
    /// Places the performance graphs to the left of the status blocks (each graph_width wide); graphs that
    /// don't fit (the title keeps some room) are hidden. Returns the new right edge for the title.
    /// </summary>
    private int LayoutGraphs(BarConfig bar, int left, int right, int top, int bottom)
    {
        var kinds = bar.Graphs;
        foreach (var k in _graphs.Keys.Where(k => !kinds.Contains(k)).ToList())
        {
            _graphs[k].Destroy();
            _graphs.Remove(k);
        }
        if (kinds.Count == 0) return right;
        int w = S(bar.GraphWidth), gap = S(4);
        int x = right - S(10);
        var placed = new Dictionary<string, Rect>();
        for (int i = kinds.Count - 1; i >= 0; i--)
        {
            if (x - w < left + S(160)) break;
            placed[kinds[i]] = new Rect(x - w, top, x, bottom);
            x -= w + gap;
        }
        foreach (var k in kinds)
        {
            if (!_graphs.TryGetValue(k, out var panel))
            {
                if (!placed.ContainsKey(k)) continue;
                _graphs[k] = panel = new GraphPanel(_wm, _output, Handle, k);
            }
            if (placed.TryGetValue(k, out var r)) panel.Place(r);
            else panel.HidePanel();
        }
        return placed.Count > 0 ? x + gap - S(6) : right;
    }

    /// <summary>New samples: repaint the graphs (only the audio one when <paramref name="audio"/> is set).</summary>
    public void RefreshGraphs(bool audio)
    {
        if (!_shown) return;
        foreach (var (kind, panel) in _graphs)
            if ((kind == "audio") == audio) panel.Refresh();
    }

    protected override void OnDestroyed() => _buffer.Dispose();

    protected override void OnPaint(Canvas c)
    {
        if (_wm.Config.Bar is not { } bar) return;
        if (_wm.Skin is { } skin) Neu.Paint(c, _buffer, skin, (canvas, surface) => Draw(canvas, bar, skin, surface));
        else Draw(c, bar, null, null);
    }

    /// <summary>
    /// Paints the bar. With the neumorphic <paramref name="skin"/> the canvas already shows the material and draws on
    /// <paramref name="surface"/>: buttons are raised or recessed instead of having the colors of the bar's config.
    /// </summary>
    private void Draw(Canvas c, BarConfig bar, NeuSkin? skin, LayeredSurface? surface)
    {
        _hits.Clear();
        var cfg = _wm.Config;
        var colors = bar.Colors;
        var font = bar.Font ?? cfg.Font;
        c.SetFont(Fonts.Get(font.Family, font.Size, _output.Dpi));
        var full = new Rect(0, 0, c.Width, c.Height);
        if (skin == null) c.Fill(full, colors.Background);
        double scale = _output.Dpi / 96.0, depth = skin != null ? Math.Min(skin.Depth, 5) * 0.6 * scale : 0;

        int pad = S(skin != null ? 9 : 7), x = S(skin != null ? 8 : 2), inset = S(skin != null ? 5 : 2), spacing = S(skin != null ? 8 : 2);
        var tree = _wm.Tree;

        int iconSize = Math.Max(12, Math.Min(S(16), c.Height - 2 * inset - S(6)));
        int iconGap = S(4);
        int groupPad = S(3);
        uint groupColor = cfg.GroupLinesColor ?? cfg.Focused.Indicator;

        // Icons come in groups (one per tile); a group of several windows is outlined.
        int GroupsWidth(List<(List<IntPtr> Icons, bool Outline)> groups) =>
            groups.Sum(g => g.Icons.Count * (iconSize + iconGap) + (g.Outline ? 2 * groupPad + iconGap : 0));

        // height and ink: what the button looks like in the neumorphic skin.
        Rect Button(string label, WorkspaceColor wc, double height, uint? ink, int minWidth = 0, List<(List<IntPtr> Icons, bool Outline)>? groups = null)
        {
            uint textColor = ink ?? wc.Text;
            int textW = c.MeasureWidth(label);
            int iconsW = groups is { Count: > 0 } ? GroupsWidth(groups) : 0;
            int w = Math.Max(textW + 2 * pad + iconsW, minWidth);
            var r = new Rect(x, inset, x + w, c.Height - inset);
            if (skin != null)
            {
                Neu.Shape(surface!, r, 8 * scale, height, depth, skin);
            }
            else
            {
                c.Fill(r, wc.Background);
                c.Frame(r, wc.Border, Math.Max(1, S(1)));
            }
            if (iconsW == 0)
            {
                c.Text(label, r, textColor, C.DT_CENTER);
            }
            else
            {
                int left = r.Left + (r.Width - textW - iconsW) / 2;
                c.Text(label, new Rect(left, r.Top, left + textW, r.Bottom), textColor, C.DT_LEFT);
                int ix = left + textW + iconGap, iy = r.Top + (r.Height - iconSize) / 2;
                foreach (var (icons, outline) in groups!)
                {
                    if (outline)
                    {
                        int gw = icons.Count * (iconSize + iconGap) - iconGap + 2 * groupPad;
                        int top = Math.Max(r.Top + 1, iy - groupPad), bottom = Math.Min(r.Bottom - 1, iy + iconSize + groupPad);
                        if (skin != null) Neu.Shape(surface!, new Rect(ix, top, ix + gw, bottom), 5 * scale, -1, depth * 0.6, skin);
                        else c.RoundFrame(new Rect(ix, top, ix + gw, bottom), S(4), groupColor, Math.Max(1, S(1.5)));
                        ix += groupPad;
                    }
                    foreach (var icon in icons)
                    {
                        IconCache.Draw(c.Hdc, icon, ix, iy, iconSize);
                        ix += iconSize + iconGap;
                    }
                    if (outline) ix += groupPad + iconGap;
                }
            }
            x += w + spacing;
            return r;
        }

        if (bar.WorkspaceButtons)
        {
            foreach (var ws in _output.Children)
            {
                string label = bar.StripWorkspaceNumbers ? WorkspaceNames.StripNumber(ws.Name)
                    : bar.StripWorkspaceName ? WorkspaceNames.StripName(ws.Name) : ws.Name;
                bool urgent = Tree.WindowsIn(ws).Any(w => w.Urgent);
                var wc = urgent ? colors.UrgentWorkspace
                    : ws == tree.FocusedWorkspace ? colors.FocusedWorkspace
                    : ws == _output.CurrentWorkspace ? colors.ActiveWorkspace
                    : colors.InactiveWorkspace;
                List<(List<IntPtr> Icons, bool Outline)>? groups = null;
                if (bar.WorkspaceIcons)
                {
                    groups = new();
                    int budget = 8;
                    var tiles = bar.WorkspaceGroups ? WorkspaceTiles.Of(ws) : new List<List<Node>> { Tree.WindowsIn(ws).ToList() };
                    foreach (var tile in tiles)
                    {
                        if (budget <= 0) break;
                        var icons = tile.Select(n => n.Tag as ManagedWindow).OfType<ManagedWindow>()
                            .DistinctBy(m => m.ProcessName, StringComparer.OrdinalIgnoreCase)
                            .Select(IconCache.Get).Where(i => i != 0).Take(budget).ToList();
                        if (icons.Count == 0) continue;
                        budget -= icons.Count;
                        groups.Add((icons, bar.WorkspaceGroups && tile.Count >= 2));
                    }
                }
                // The active workspace is raised, the one another monitor shows a little, the rest lie in the bar.
                var (height, ink) = skin == null ? (0, (uint?)null)
                    : urgent ? (1, skin.Palette.Urgent)
                    : ws == tree.FocusedWorkspace ? (1, skin.Palette.AccentText)
                    : ws == _output.CurrentWorkspace ? (0.5, skin.Palette.Text)
                    : (-1.0, (uint?)skin.Palette.Dim);
                var r = Button(label, wc, height, ink, S(bar.WorkspaceMinWidth), groups);
                _hits.Add((r, HitKind.Workspace, ws.Name));
            }
        }
        if (bar.BindingModeIndicator && _wm.Mode != "default")
            Button(_wm.Mode, colors.BindingMode, 1, skin?.Palette.AccentText);
        if (_wm.GameMode)
            _hits.Add((Button(L.T("game mode"), colors.BindingMode, 1, skin?.Palette.AccentText), HitKind.GameMode, ""));
        if (_wm.Paused)
            _hits.Add((Button(L.T("tiling paused"), colors.UrgentWorkspace, 1, skin?.Palette.Urgent), HitKind.Paused, ""));
        if (_wm.ConfigErrors.Count > 0)
            _hits.Add((Button(_wm.ConfigErrors.Count == 1 ? L.T("config error") : L.F("{0} config errors", _wm.ConfigErrors.Count),
                colors.UrgentWorkspace, 1, skin?.Palette.Urgent), HitKind.ConfigErrors, ""));

        // Status blocks, right to left.
        int right = c.Width - S(6);
        var blocks = _wm.Status.Blocks;
        int sepWidth = S(9);
        for (int i = blocks.Count - 1; i >= 0; i--)
        {
            var b = blocks[i];
            if (b.Text.Length == 0) continue;
            int w = c.MeasureWidth(b.Text);
            int bpad = b.Background.HasValue || b.Urgent ? S(5) : 0;
            var r = new Rect(right - w - 2 * bpad, inset, right, c.Height - inset);
            if (r.Left < x + S(40)) break;
            uint fg = b.Urgent ? colors.UrgentWorkspace.Text : b.Color ?? colors.Statusline;
            if (skin != null)
            {
                var p = skin.Palette;
                uint under = b.Urgent ? p.Base : b.Background ?? p.Base;
                if (bpad > 0) Neu.Shape(surface!, r, 6 * scale, b.Urgent ? 1 : -1, depth, skin, under);
                fg = b.Urgent ? p.Urgent : NeuPalette.Readable(b.Color ?? p.Text, under, b.Color != null ? 3.2 : 4.5);
            }
            else if (b.Urgent)
            {
                c.Fill(r, colors.UrgentWorkspace.Background);
            }
            else if (b.Background is uint bg)
            {
                c.Fill(r, bg);
            }
            c.Text(b.Text, new Rect(r.Left + bpad, r.Top, r.Right - bpad, r.Bottom), fg, C.DT_LEFT);
            right = r.Left;
            if (i > 0 && b.Separator)
            {
                if (bar.SeparatorSymbol != null)
                {
                    int sw = c.MeasureWidth(bar.SeparatorSymbol) + S(8);
                    c.Text(bar.SeparatorSymbol, new Rect(right - sw, 0, right, c.Height), skin?.Palette.Dim ?? colors.Separator, C.DT_CENTER);
                    right -= sw;
                }
                else
                {
                    int bw = Math.Max(S(b.SeparatorWidth), sepWidth);
                    int mid = right - bw / 2;
                    if (skin != null) Neu.Groove(surface!, mid, S(7), c.Height - S(7), skin, scale);
                    else c.Fill(new Rect(mid, S(5), mid + Math.Max(1, S(1)), c.Height - S(5)), colors.Separator);
                    right -= bw;
                }
            }
        }

        right = LayoutGraphs(bar, x, right, inset, c.Height - inset);

        // Title of the window focused on this output's workspace.
        if (bar.ShowTitle && _output.CurrentWorkspace is { } cur)
        {
            var leaf = Tree.DescendFocused(cur);
            if (leaf.Kind == NodeKind.Window && leaf.Parent != null)
            {
                bool focusedOutput = tree.FocusedOutput == _output;
                var tr = new Rect(x + S(8), 0, right - S(12), c.Height);
                if (bar.WorkspaceIcons && leaf.Tag is ManagedWindow lmw && tr.Width > S(80))
                {
                    var icon = IconCache.Get(lmw);
                    if (icon != 0)
                    {
                        IconCache.Draw(c.Hdc, icon, tr.Left, (c.Height - iconSize) / 2, iconSize);
                        tr = new Rect(tr.Left + iconSize + S(6), tr.Top, tr.Right, tr.Bottom);
                    }
                }
                uint titleColor = skin != null ? focusedOutput ? skin.Palette.Text : skin.Palette.Dim : focusedOutput ? colors.Statusline : colors.Separator;
                if (tr.Width > S(40)) c.Text(leaf.Title, tr, titleColor, C.DT_LEFT);
            }
        }
    }

    protected override bool WndProc(uint msg, IntPtr wParam, IntPtr lParam, out IntPtr result)
    {
        if (NoActivate(msg, out result)) return true;
        switch (msg)
        {
            case C.WM_LBUTTONDOWN:
            {
                int x = LoWord(lParam), y = HiWord(lParam);
                foreach (var (r, kind, arg) in _hits)
                {
                    if (!r.Contains(x, y)) continue;
                    switch (kind)
                    {
                        case HitKind.Workspace:
                            _wm.RunCommand("workspace \"" + arg.Replace("\"", "\\\"") + "\"", fromUser: false);
                            break;
                        case HitKind.ConfigErrors:
                            _wm.OpenLog();
                            break;
                        case HitKind.GameMode:
                            _wm.GameModeCommand("off");
                            break;
                        case HitKind.Paused:
                            _wm.TogglePause();
                            break;
                    }
                    break;
                }
                return true;
            }
            case C.WM_MOUSEWHEEL:
            {
                int delta = HiWord(wParam);
                if (_output.CurrentWorkspace is { } ws && _wm.Tree.FocusedWorkspace != ws) _wm.Tree.ShowWorkspace(ws);
                _wm.RunCommand(delta > 0 ? "workspace prev_on_output" : "workspace next_on_output", fromUser: false);
                return true;
            }
            case C.WM_DPICHANGED:
                result = 0;
                return true;
        }
        return false;
    }
}

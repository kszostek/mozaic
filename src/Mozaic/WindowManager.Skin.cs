using System.Text.Json;
using Mozaic.Core;
using Mozaic.Core.Config;
using Mozaic.Core.Neumorphism;
using Mozaic.Native;
using Mozaic.Platform;
using Mozaic.State;
using Mozaic.UI;

namespace Mozaic;

/// <summary>The skin, and what the neumorphic one puts around the windows.</summary>
internal sealed partial class WindowManager
{
    private readonly Plates _plates = new();
    private readonly Dictionary<Node, DeskWindow> _desks = new();
    private string? _skinOverride, _themeOverride; // from the "skin" command, until the config is reloaded
    private bool _restackQueued;
    private nuint _themeTimer;

    /// <summary>The neumorphic skin, or null for the classic look.</summary>
    public NeuSkin? Skin { get; private set; }

    /// <summary>Works out the skin from the config, the "skin" command and the Windows theme; true when it changed.</summary>
    private bool UpdateSkin()
    {
        NeuSkin? skin = null;
        if ((_skinOverride ?? Config.Skin) == "neumorphism")
        {
            if (_themeOverride != null) (Config.Neumorphism.Theme, Config.Neumorphism.Background) = (_themeOverride, null);
            skin = NeuSkin.Create(Config, SystemTheme.IsDark());
        }
        if (skin == Skin) return false;
        Skin = skin;
        return true;
    }

    /// <summary>skin classic|neumorphism|toggle, or light|dark for the neumorphic one.</summary>
    public string? SkinCommand(string arg)
    {
        arg = arg.ToLowerInvariant();
        if (arg == "toggle") _skinOverride = Skin == null ? "neumorphism" : "classic";
        else if (arg is "light" or "dark") (_skinOverride, _themeOverride) = ("neumorphism", arg);
        else if (ConfigParser.SkinName(arg) is { } name) _skinOverride = name;
        else return "usage: skin classic|neumorphism|toggle|light|dark";
        if (UpdateSkin()) ApplySkin();
        return null;
    }

    /// <summary>Windows switched between light and dark (or something else in its settings changed).</summary>
    public void OnSystemSettingsChanged()
    {
        if (Skin == null) return;
        Dispatcher.ClearTimer(ref _themeTimer);
        _themeTimer = Dispatcher.SetTimeout(200, () =>
        {
            _themeTimer = 0;
            if (!_stopping && UpdateSkin()) ApplySkin();
        });
    }

    /// <summary>
    /// get_skin: the skin and the plates of the windows. With a file name as payload also draws what Mozaic shows on the
    /// screen into that file (PNG), with stand-ins for the windows of other programs.
    /// </summary>
    private void WriteSkin(Utf8JsonWriter w, string file)
    {
        w.WriteStartObject();
        w.WriteString("skin", Skin == null ? "classic" : "neumorphism");
        if (Skin is { } s)
        {
            w.WriteString("theme", s.Palette.IsDark ? "dark" : "light");
            w.WriteString("background", "#" + s.Palette.Base.ToString("x6"));
            w.WriteString("accent", "#" + s.Palette.Accent.ToString("x6"));
        }
        w.WriteNumber("desks", _desks.Count);
        w.WriteBoolean("topmost", _plates.Stacked().Concat(_tabs.Stacked()).Any(d => (User32.GetWindowLongW(d.Handle, C.GWL_EXSTYLE) & (int)C.WS_EX_TOPMOST) != 0));
        w.WriteStartArray("plates");
        foreach (var (plate, height, moving) in _plates.Shown())
        {
            w.WriteStartObject();
            w.WriteNumber("con_id", plate.Window.Id);
            w.WriteString("title", plate.Window.Title);
            w.WriteNumber("goal", plate.Height);
            w.WriteNumber("height", Math.Round(height, 3));
            w.WriteBoolean("moving", moving);
            w.WriteBoolean("accent_line", plate.Line != null);
            TreeJson.WriteRect(w, "rect", plate.Rect);
            TreeJson.WriteRect(w, "opening", plate.Opening);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        // Of the tiled windows and what belongs directly above them, from top to bottom.
        w.WriteStartArray("order");
        var ours = _lines.Stacked().Select(d => (d.Handle, "line")).Concat(_tabs.Stacked().Select(d => (d.Handle, "title")))
            .Concat(_plates.Stacked().Select(d => (d.Handle, "plate"))).Concat(_desks.Values.Select(d => (d.Handle, "desk")))
            .DistinctBy(d => d.Handle).ToDictionary(d => d.Handle, d => d.Item2);
        foreach (var h in WindowQuery.TopLevelWindows())
        {
            if (ours.TryGetValue(h, out var kind)) w.WriteStringValue(kind);
            else if (_windows.TryGetValue(h, out var mw) && mw.Node.Visible && !mw.HiddenByUs) w.WriteStringValue(mw.Node.InFloating ? "floating" : "window");
        }
        w.WriteEndArray();
        if (file.Length > 0)
        {
            ScreenPicture.Write(file, Tree.FocusedOutput ?? Tree.Outputs[0], _windows, Skin?.Palette.IsDark == true);
            w.WriteString("picture", file);
        }
        w.WriteEndObject();
    }

    /// <summary>Everything is laid out and drawn again.</summary>
    private void ApplySkin()
    {
        Log.Info(Skin is { } s ? $"skin: neumorphism (#{s.Palette.Base:x6}, {(s.Palette.IsDark ? "dark" : "light")})" : "skin: classic");
        if (Skin == null) HideSkin();
        RefreshOutputs();
        _lines.ForgetOrder();
        InvalidateDecorations();
        RequestApply();
    }

    private void HideSkin()
    {
        _plates.HideAll();
        foreach (var d in _desks.Values) d.Destroy();
        _desks.Clear();
    }

    /// <summary>Raises the active window and sinks the others (after every layout pass).</summary>
    private void UpdatePlates()
    {
        if (Skin is not { } skin)
        {
            if (_plates.Count > 0 || _desks.Count > 0) HideSkin();
            return;
        }
        UpdateDesks(skin);
        var plates = new List<Plates.Plate>();
        foreach (var o in Tree.Outputs)
        {
            var ws = o.CurrentWorkspace;
            if (ws == null || !ws.Visible || IsCovered(o)) continue;
            bool here = ws == Tree.FocusedWorkspace;
            var focus = here ? Tree.Focused : Tree.DescendFocused(ws);
            foreach (var n in Tree.WindowsIn(ws))
            {
                if (!n.Visible || n.InFloating || n.PlateRect.IsEmpty) continue;
                bool active = focus != null && (focus == n || (focus.Kind != NodeKind.Window && Tree.IsAncestor(focus, n)));
                // The window that would get the focus on another monitor rises only a little.
                double height = active ? here ? 1 : 0.4 : skin.Recessed ? -1 : 0;
                uint? line = n.Urgent ? skin.Palette.Urgent : active && here && skin.AccentLine ? skin.Palette.Accent : null;
                plates.Add(new Plates.Plate(n, n.PlateRect, n.PlateCell, n.WindowRect, o.LayoutArea, height, line, o.Dpi));
            }
        }
        _plates.Update(plates, skin);
        Restack();
    }

    private void UpdateDesks(NeuSkin skin)
    {
        foreach (var o in _desks.Keys.Where(o => !skin.Desk || !Tree.Outputs.Contains(o)).ToList())
        {
            _desks[o].Destroy();
            _desks.Remove(o);
        }
        if (!skin.Desk) return;
        foreach (var o in Tree.Outputs)
        {
            if (!_desks.TryGetValue(o, out var desk)) _desks[o] = desk = new DeskWindow();
            desk.Show(o.OutputRect, skin.Palette.Base);
        }
    }

    /// <summary>Restacks once the current message is done.</summary>
    public void QueueRestack()
    {
        if (_restackQueued || Skin == null) return;
        _restackQueued = true;
        Dispatcher.Post(() =>
        {
            _restackQueued = false;
            if (!_stopping && !Paused && Skin != null) Restack();
        });
    }

    /// <summary>
    /// Puts the plates, the titles and the group lines directly above the tiled windows, below floating and foreign
    /// ones: Windows raises a tiled window above them whenever it gets the focus.
    /// </summary>
    private void Restack()
    {
        var ours = _lines.Stacked().Concat(_tabs.Stacked()).Concat(_plates.Stacked()).ToList();
        var order = WindowQuery.TopLevelWindows(); // top to bottom
        KeepDesksBelow(order);
        if (ours.Count == 0) return;
        bool Tiled(IntPtr h) => _windows.TryGetValue(h, out var mw) && mw.Node.Visible && !mw.HiddenByUs && !mw.Node.InFloating;
        // A tiled window that is being dragged stays above all of it.
        int top = order.FindIndex(h => Tiled(h) && !_windows[h].InMoveSize);
        var handles = ours.Select(d => d.Handle).ToHashSet();
        int above = top >= 0 ? order.FindLastIndex(Math.Max(0, top - 1), h => !handles.Contains(h)) : order.FindLastIndex(Tiled);
        if (top == 0) above = -1;
        if (top >= 0 && !ours.Any(d => d.NeedsShow) && order.Skip(above + 1).Take(top - above - 1).SequenceEqual(ours.Select(d => d.Handle))) return;

        // HWND_TOP would not do: for a process in the background that is still below the window in the foreground.
        // Directly behind the last topmost window is fine, they don't become topmost there.
        IntPtr after = above >= 0 ? order[above] : C.HWND_TOP;
        const uint flags = C.SWP_NOMOVE | C.SWP_NOSIZE | C.SWP_NOACTIVATE | C.SWP_NOOWNERZORDER;
        var batch = User32.BeginDeferWindowPos(ours.Count);
        foreach (var d in ours)
        {
            uint show = d.NeedsShow ? C.SWP_SHOWWINDOW : 0;
            if (batch != 0) batch = User32.DeferWindowPos(batch, d.Handle, after, 0, 0, 0, 0, flags | show);
            else User32.SetWindowPos(d.Handle, after, 0, 0, 0, 0, flags | show);
            after = d.Handle;
            d.NeedsShow = false;
        }
        if (batch != 0) User32.EndDeferWindowPos(batch);
    }

    /// <summary>Something may have sent a window to the very bottom (Alt+Esc does), behind the material.</summary>
    private void KeepDesksBelow(List<IntPtr> order)
    {
        if (_desks.Count == 0) return;
        int last = order.FindLastIndex(h => _windows.TryGetValue(h, out var mw) && mw.Node.Visible && !mw.HiddenByUs);
        foreach (var d in _desks.Values)
            if (order.IndexOf(d.Handle) < last) d.SendToBottom();
    }
}

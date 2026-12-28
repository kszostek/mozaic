using Mozaic.Core;
using Mozaic.Core.Config;
using Mozaic.Platform;
using Mozaic.Status;
using Mozaic.UI;

namespace Mozaic;

/// <summary>Visual effects: group lines, opacity by recent use, the hold-to-show cheat sheet.</summary>
internal sealed partial class WindowManager
{
    private GroupLines _lines = null!;
    private OpacityWorker _opacity = null!;
    private Cheatsheet _cheatsheet = null!;
    private KeyboardLights _lights = null!;
    private nuint _modifierPoll;
    private long _focusSeq;
    private Node? _mruLast;
    private (int Vk, Modifiers Mods) _trigger;

    public GroupLines Lines => _lines;

    private void CreateEffects()
    {
        _opacity = new OpacityWorker(Path.Combine(Options.DataDir, "translucent-windows.txt"));
        _opacity.Start();
        _lines = new GroupLines(this);
        _cheatsheet = new Cheatsheet(this);
        _lights = new KeyboardLights(this, _cheatsheet);
        _lights.Configure();
        InputHooks.OnModifierHeld = OnModifierHeld;
        _perf = new PerfMonitor();
        _perf.Updated += () =>
        {
            foreach (var b in _bars.Values) b.RefreshGraphs(audio: false);
            _dock.RefreshGraphs();
            _side.RefreshGraphs(audio: false);
        };
        _perf.AudioUpdated += () =>
        {
            foreach (var b in _bars.Values) b.RefreshGraphs(audio: true);
            _dock.RefreshGraphs();
            _side.RefreshGraphs(audio: true);
        };
        Cover = new ScreenCover(this);
        _dock = new DockManager(this);
        _side = new SideManager(this);
        ConfigureGraphs();
    }

    /// <summary>$mod was pressed or released, or another modifier changed while it is held.</summary>
    private void OnModifierHeld(bool held, Modifiers mods)
    {
        _lines.SetModifierHeld(held && Config.GroupLines == "on");
        _lights.SetModifiers(held, mods);
        if (!held) Dispatcher.ClearTimer(ref _modifierPoll);
        else if (_modifierPoll == 0) _modifierPoll = Dispatcher.SetInterval(500, InputHooks.SyncModifiers);
    }

    private void DestroyEffects(int opacityTimeoutMs)
    {
        _lights.Dispose();
        _opacity.Shutdown(opacityTimeoutMs);
        _perf.Dispose();
        _lines.DestroyAll();
        _cheatsheet.Destroy();
    }

    private PerfMonitor _perf = null!;
    private string _graphsKey = "";

    public PerfMonitor Perf => _perf;

    private DockManager _dock = null!;

    public DockManager Dock => _dock;

    private SideManager _side = null!;

    public SideManager Side => _side;

    public ScreenCover Cover { get; private set; } = null!;

    public bool IsDetached(IntPtr hwnd) => _detached.ContainsKey(hwnd);

    /// <summary>The dock, the side column or the taskbar was shown or hidden: the windows get a different area.</summary>
    public void OnDockChanged()
    {
        ConfigureGraphs();
        RefreshOutputs();
        RequestApply();
    }

    /// <summary>Starts the samplers for the graphs of the bar, the dock and the side column (again only when their settings changed).</summary>
    private void ConfigureGraphs()
    {
        var bar = Config.Bar;
        bool onBar = bar != null && bar.Mode != "invisible" && bar.Graphs.Count > 0, onDock = _dock.Enabled && Config.Dock.ShowsGraphs;
        bool atSide = _side.ShowsGraphs;
        var none = new List<string>();
        var kinds = (onBar ? bar!.Graphs : none).Union(onDock ? Config.Dock.Graphs : none).Union(atSide ? Config.Sidebar.Graphs : none).ToList();
        int width = Math.Max(Math.Max(onBar ? bar!.GraphWidth : 0, onDock ? Config.Dock.GraphWidth : 0), atSide ? Config.Sidebar.Width : 0);
        int interval = bar?.GraphInterval ?? 1000, capacity = Math.Max(10, width / 2);
        var key = string.Join(',', kinds) + "|" + interval + "|" + capacity;
        if (key == _graphsKey) return;
        _graphsKey = key;
        _perf.Configure(kinds, interval, capacity);
    }

    /// <summary>The key binding that is running right now (for "cheatsheet", which stays while it is held).</summary>
    private void RunBoundCommand(string command, int vk, Modifiers mods)
    {
        _trigger = (vk, mods);
        try { RunCommand(command, fromUser: true); }
        finally { _trigger = default; }
    }

    public Modifiers ModKey =>
        Config.Variables.TryGetValue("$mod", out var m) && KeyNames.TryParseModifier(m, out var mods) ? mods : Modifiers.Alt;

    /// <summary>cheatsheet [show|hide|toggle]: from a key binding it stays while the keys are held.</summary>
    public string? Cheatsheet(string arg)
    {
        switch (arg)
        {
            case "" when _trigger.Vk != 0:
                // From a key binding: visible only while the keys are held (a quick tap shows nothing).
                if (InputHooks.IsPhysicallyDown(_trigger.Vk)) _cheatsheet.ShowHeld(_trigger.Vk, _trigger.Mods);
                return null;
            case "":
                if (_cheatsheet.IsVisible) _cheatsheet.Hide();
                else _cheatsheet.ShowFor();
                return null;
            case "show": _cheatsheet.ShowFor(); return null;
            case "hide": _cheatsheet.Hide(); return null;
            case "toggle":
                if (_cheatsheet.IsVisible) _cheatsheet.Hide();
                else _cheatsheet.ShowFor();
                return null;
            default:
                return "usage: cheatsheet [show|hide|toggle]";
        }
    }

    public bool CheatsheetVisible => _cheatsheet.IsVisible;

    /// <summary>A title bar button: focuses the window and runs the command on it (e.g. "split toggle").</summary>
    public void RunTileCommand(Node window, string command)
    {
        if (window.Parent == null || _stopping) return;
        Tree.Focus(window);
        RunCommand(command, fromUser: false);
        RequestFocusSync(false);
    }

    private void UpdateEffects()
    {
        TrackFocusHistory();
        UpdateOpacity();
        UpdateGroupLines();
    }

    private void TrackFocusHistory()
    {
        var w = Tree.FocusedWindow;
        if (w == null || w == _mruLast || w.Tag is not ManagedWindow mw) return;
        mw.FocusSeq = ++_focusSeq;
        _mruLast = w;
    }

    /// <summary>
    /// inactive_opacity: the active window is opaque, the previously used one slightly transparent, and the
    /// longer ago a window was used, the more transparent it is (down to the minimum).
    /// </summary>
    private void UpdateOpacity()
    {
        if (Config.InactiveOpacity is not int first || Paused)
        {
            foreach (var mw in _windows.Values) _opacity.Set(mw, 255);
            return;
        }
        var focused = Tree.Focused;
        var focusedWin = Tree.FocusedWindow;
        HashSet<Node>? activeGroup = focused is { Kind: NodeKind.Container or NodeKind.Workspace }
            ? Tree.WindowsIn(focused).ToHashSet()
            : null;
        int rank = 1;
        foreach (var mw in _windows.Values.Where(w => w.Node.Visible && !w.HiddenByUs && w.Node.Parent != null)
                     .OrderByDescending(w => w.FocusSeq))
        {
            var n = mw.Node;
            bool opaque = n == focusedWin || activeGroup?.Contains(n) == true || n.Fullscreen || mw.NativeFullscreen ||
                          mw.NativeMaximized || (Config.OpacityIgnore.Count > 0 && Config.OpacityIgnore.Any(c => c.Matches(mw.Facts(false))));
            _opacity.Set(mw, opaque ? (byte)255 : OpacityCurve.ToAlpha(OpacityCurve.Percent(rank++, first, Config.InactiveOpacityMin)));
        }
    }

    private void UpdateGroupLines()
    {
        if (Config.GroupLines == "off" || Paused)
        {
            if (_lines.Count > 0) _lines.HideAll();
            return;
        }
        var lines = new List<GroupLines.Line>();
        uint color = Config.GroupLinesColor ?? Skin?.Palette.Accent ?? Config.Focused.Indicator;
        foreach (var o in Tree.Outputs)
        {
            var ws = o.CurrentWorkspace;
            if (ws == null || !ws.Visible) continue;
            bool fullscreen = Tree.WindowsIn(ws).Any(w => w.Visible && (w.Fullscreen ||
                (w.Tag is ManagedWindow m && (m.NativeFullscreen || m.NativeMaximized))));
            if (fullscreen) continue;
            var focus = ws == Tree.FocusedWorkspace ? Tree.Focused : Tree.DescendFocused(ws);
            foreach (var e in GroupEdges.Compute(ws, focus, LayoutSettingsFor(o).InnerGap))
                lines.Add(new GroupLines.Line(e, color, o.Dpi));
        }
        _lines.Update(lines, Tree.Focused, Config.GroupLines == "always");
    }

    /// <summary>Opaque again when a window leaves the layout (minimized, closed, no longer managed).</summary>
    private void ResetOpacity(ManagedWindow mw) => _opacity.Set(mw, 255);

    private bool _locked;

    public void OnSessionLock(bool locked)
    {
        _locked = locked;
        _lines.SetSuspended(locked || PausedForGame("animations"));
    }
}

using System.Globalization;
using System.Text.Json;
using Mozaic.Core;
using Mozaic.Core.Config;
using Mozaic.Native;
using Mozaic.Platform;
using Mozaic.State;
using Mozaic.Status;

namespace Mozaic.UI;

/// <summary>
/// The docks of all monitors and what stands behind them: which programs are pinned and running, the notification
/// area, the wallpaper for the glass, and the Windows taskbar that the dock replaces. Main thread only; the shell
/// is asked on its own thread (<see cref="ShellApps"/>).
/// </summary>
internal sealed class DockManager : IDockActions
{
    private readonly WindowManager _wm;
    private readonly DockData _data;
    private readonly FrameClock _clock;
    private readonly WindowsTaskbar _taskbar;
    private readonly Dictionary<Node, Dock> _docks = new();
    private readonly Dictionary<Node, IntPtr> _covering = new();
    private readonly HashSet<Node> _managedFullscreen = new();

    private readonly Dictionary<IntPtr, AppInfo?> _windowApps = new(); // null = asked, no answer yet
    private readonly Dictionary<IntPtr, long> _firstSeen = new();
    private long _seen;
    private readonly List<DockApp> _pinned = new(), _running = new();
    private string _pinsKey = "";
    private int _pinsRequest;

    private TrayHost? _tray;
    private nuint _refreshTimer, _pollTimer, _minuteTimer;
    private int _polls;
    private bool _polling, _hidden, _taskbarForced, _stopped;
    private string _backdropKey = "";

    public DockManager(WindowManager wm)
    {
        _wm = wm;
        _taskbar = new WindowsTaskbar(Path.Combine(wm.Options.DataDir, "taskbar-hidden.txt"));
        _data = new DockData
        {
            GetConfig = () => wm.Config,
            Graph = kind => wm.Perf.Get(kind),
            Actions = this,
            TrayIconPlaced = (item, r) => { if (_tray != null) _tray.Positions[item.Key] = r; },
        };
        _clock = new FrameClock(OnFrame);
    }

    private DockConfig Config => _wm.Config.Dock;

    /// <summary>
    /// The real taskbar and notification area are only touched by a Mozaic that manages the whole desktop
    /// (test instances manage selected windows; --test-shell is for a separate desktop).
    /// </summary>
    private bool OwnsShell => _wm.Options.ManageOnly == null || _wm.Options.TestShell;

    public bool Enabled => Config.Enabled && !_hidden;

    // =====================================================================================
    // Monitors and the strip that belongs to the dock
    // =====================================================================================

    /// <summary>Applies the config: call before the work areas are computed.</summary>
    public void Configure()
    {
        if (_stopped) return;
        ApplyTaskbar();
        bool tray = Enabled && Config.Has("tray") && OwnsShell;
        if (tray && _tray == null)
        {
            _tray = new TrayHost(items =>
            {
                _data.Tray = items;
                ArrangeAll();
            });
            _tray.Start();
        }
        else if (!tray && _tray != null)
        {
            _tray.Stop();
            _tray = null;
            _data.Tray = Array.Empty<TrayItem>();
        }
        if (!Enabled)
        {
            Dispatcher.ClearTimer(ref _pollTimer);
            Dispatcher.ClearTimer(ref _minuteTimer);
            return;
        }
        LoadPins();
        ScheduleRefresh();
        if (_pollTimer == 0) _pollTimer = Dispatcher.SetInterval(1000, Poll);
        if (_minuteTimer == 0) ScheduleMinute();
        Poll();
    }

    private void ApplyTaskbar()
    {
        if (!OwnsShell) return;
        _taskbar.Set(Enabled && Config.HideTaskbar && !_taskbarForced);
    }

    private bool WantsDock(Node output)
    {
        if (!Enabled) return false;
        var outs = Config.Outputs;
        if (outs.Count == 0) return output.Primary || _wm.Tree.Outputs.Count == 1;
        return outs.Any(o => o == "*" || o.Equals("all", StringComparison.OrdinalIgnoreCase) || (o == "primary" && output.Primary) || _wm.Tree.FindOutput(o) == output);
    }

    /// <summary>What is left of a monitor's work area for the bar and the windows.</summary>
    public Rect WorkArea(Node output, Rect bounds, Rect workArea)
    {
        var area = _taskbar.Reclaim(workArea, bounds);
        if (!WantsDock(output)) return area;
        return area with { Bottom = Math.Max(area.Top + 100, area.Bottom - DockView.StripHeight(Config, output.Dpi)) };
    }

    /// <summary>Creates and places the docks, after the monitors or the config changed.</summary>
    public void SyncOutputs(Func<Node, (Rect Bounds, Rect WorkArea)?> monitor)
    {
        foreach (var o in _docks.Keys.Where(o => !_wm.Tree.Outputs.Contains(o) || !WantsDock(o)).ToList())
        {
            _docks[o].Destroy();
            _docks.Remove(o);
            _covering.Remove(o);
        }
        foreach (var o in _wm.Tree.Outputs)
        {
            if (!WantsDock(o) || monitor(o) is not { } m) continue;
            if (!_docks.TryGetValue(o, out var dock)) _docks[o] = dock = new Dock(new DockView { Data = _data });
            dock.View.Area = _taskbar.Reclaim(m.WorkArea, m.Bounds);
            dock.View.Dpi = o.Dpi;
            dock.Arrange();
        }
        UpdateBackdrops();
        UpdateVisibility();
    }

    private void ArrangeAll()
    {
        foreach (var d in _docks.Values) d.Arrange();
    }

    private bool OnFrame()
    {
        long now = Environment.TickCount64;
        bool more = false;
        foreach (var d in _docks.Values) more |= d.Frame(now);
        return more;
    }

    public void RequestFrame() => _clock.Request();

    public void RefreshGraphs()
    {
        foreach (var d in _docks.Values)
            if (d.Shown && d.Graphs.Kinds.Count > 0) d.Graphs.Refresh();
    }

    // =====================================================================================
    // Pinned programs
    // =====================================================================================

    /// <summary>Reads the pinned programs again (they may have changed on the Windows taskbar).</summary>
    public void ForgetPins() => _pinsKey = "\0";

    private void LoadPins()
    {
        var pins = Config.Pins.Select(p => new TaskbarPins.Pin(p.Name ?? "", TaskbarPins.Resolve(p.Target, _wm.ConfigPath))).ToList();
        var key = string.Join('\n', pins.Select(p => p.Target + "\t" + p.Name));
        if (key == _pinsKey && _pinned.Count > 0) return;
        _pinsKey = key;
        int request = ++_pinsRequest;
        ShellApps.Post(() =>
        {
            var list = pins.Count > 0 ? pins : TaskbarPins.Read();
            // The names first, then the icons one by one (large icons can take a moment).
            Dispatcher.Post(() => { if (request == _pinsRequest) SetPins(list); });
            for (int i = 0; i < list.Count; i++)
            {
                var info = ShellApps.Describe(list[i].Target, list[i].Name);
                int index = i;
                if (info == null) Log.Warn("dock: " + list[i].Target + " was not found");
                else Dispatcher.Post(() => { if (request == _pinsRequest) SetPinInfo(index, info); });
            }
            Dispatcher.Post(RefreshWindows);
        });
    }

    private void SetPins(List<TaskbarPins.Pin> pins)
    {
        var before = _pinned.ToDictionary(p => p.Key);
        _pinned.Clear();
        foreach (var p in pins)
        {
            var key = "pin " + p.Target;
            if (_pinned.Any(x => x.Key == key)) continue;
            var app = before.GetValueOrDefault(key) ?? new DockApp { Key = key, Pinned = true, Target = p.Target };
            app.Name = p.Name.Length > 0 ? p.Name : Path.GetFileNameWithoutExtension(p.Target);
            _pinned.Add(app);
        }
        PublishApps();
        ArrangeAll();
    }

    private void SetPinInfo(int index, AppInfo info)
    {
        var app = _pinned.Find(p => p.Target == info.Target);
        if (app == null) return;
        app.Name = info.Name;
        app.AppId = info.AppId;
        app.ExePath = info.ExePath;
        app.Icon = info.Icon;
        foreach (var d in _docks.Values) d.Apps.Refresh();
    }

    private void PublishApps()
    {
        _data.Apps.Clear();
        _data.Apps.AddRange(_pinned);
        if (Config.ShowRunning) _data.Apps.AddRange(_running);
    }

    private static bool Matches(DockApp app, AppInfo window)
    {
        if (app.AppId != null && window.AppId != null) return app.AppId.Equals(window.AppId, StringComparison.OrdinalIgnoreCase);
        return app.ExePath != null && window.ExePath != null && app.ExePath.Equals(window.ExePath, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Changes the pinned programs in the config file (and from then on the dock no longer follows the taskbar).</summary>
    private void SavePins(IEnumerable<DockApp> apps)
    {
        try
        {
            var doc = new ConfigDocument(File.ReadAllText(_wm.ConfigPath));
            var lines = apps.Select(a => TaskbarPins.ToConfigValue(a.Name, a.Target, _wm.ConfigPath)).ToList();
            doc.SetAll("pin", lines, "dock");
            File.WriteAllText(_wm.ConfigPath, doc.Text);
            Config.Pins.Clear();
            Config.Pins.AddRange(ConfigParser.Parse(doc.Text).Dock.Pins);
            LoadPins();
            ScheduleRefresh();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _wm.Notify("Mozaic", L.F("The configuration could not be saved: {0}", e.Message));
        }
    }

    // =====================================================================================
    // Running programs
    // =====================================================================================

    /// <summary>Window events that can change what belongs on the dock.</summary>
    public void OnWinEvent(uint ev, IntPtr hwnd)
    {
        if (!Enabled) return;
        switch (ev)
        {
            case C.EVENT_OBJECT_SHOW:
                if (_taskbar.Hidden && WindowQuery.ClassName(hwnd) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") _taskbar.Enforce();
                ScheduleRefresh();
                break;
            case C.EVENT_OBJECT_HIDE or C.EVENT_OBJECT_CLOAKED or C.EVENT_OBJECT_UNCLOAKED or C.EVENT_SYSTEM_MINIMIZEEND:
                ScheduleRefresh();
                break;
            case C.EVENT_OBJECT_DESTROY:
                _windowApps.Remove(hwnd);
                _firstSeen.Remove(hwnd);
                if (_data.Apps.Any(a => a.Windows.Contains(hwnd))) ScheduleRefresh();
                break;
            case C.EVENT_SYSTEM_FOREGROUND:
                foreach (var a in _data.Apps)
                    if (a.Windows.Contains(hwnd)) a.Urgent = false;
                ScheduleRefresh();
                UpdateVisibility();
                break;
            case C.EVENT_OBJECT_LOCATIONCHANGE:
                if (hwnd == User32.GetForegroundWindow() || _covering.ContainsValue(hwnd)) UpdateVisibility();
                break;
        }
    }

    public void OnFlash(IntPtr hwnd)
    {
        var app = _data.Apps.Find(a => a.Windows.Contains(hwnd));
        if (app == null || app.Active) return;
        app.Urgent = true;
        foreach (var d in _docks.Values) d.Apps.Refresh();
    }

    public void ScheduleRefresh()
    {
        if (!Enabled || _refreshTimer != 0) return;
        _refreshTimer = Dispatcher.SetTimeout(60, () =>
        {
            _refreshTimer = 0;
            RefreshWindows();
        });
    }

    /// <summary>The windows Windows would show on its taskbar (also those Mozaic keeps on hidden workspaces).</summary>
    private bool BelongsOnTaskbar(IntPtr hwnd)
    {
        uint ex = WindowQuery.ExStyle(hwnd);
        bool appWindow = (ex & C.WS_EX_APPWINDOW) != 0;
        if (!appWindow && ((ex & (C.WS_EX_TOOLWINDOW | C.WS_EX_NOACTIVATE)) != 0 || WindowQuery.Owner(hwnd) != 0)) return false;
        if (_wm.Windows.ContainsKey(hwnd) || _wm.IsDetached(hwnd)) return true;
        if (_wm.Options.ManageOnly != null) return false;
        if (!User32.IsWindowVisible(hwnd) || WindowQuery.Pid(hwnd) == WindowQuery.OwnPid) return false;
        if (WindowRules.IsSystemClass(WindowQuery.ClassName(hwnd)) || WindowQuery.IsCloaked(hwnd)) return false;
        if (User32.GetWindowTextLengthW(hwnd) == 0) return false;
        return !WindowRules.IsSystemProcess(WindowQuery.EffectiveProcessName(hwnd, WindowQuery.ClassName(hwnd)));
    }

    private void RefreshWindows()
    {
        if (!Enabled || _stopped) return;
        var windows = WindowQuery.TopLevelWindows().Where(BelongsOnTaskbar).ToList(); // most recently used first
        var foreground = User32.GetForegroundWindow();
        var all = _pinned.Concat(_running).ToList();
        var before = all.ToDictionary(a => a, a => a.Windows.ToList());
        foreach (var a in all) a.Windows.Clear();
        foreach (var hwnd in windows)
        {
            if (!_windowApps.TryGetValue(hwnd, out var info))
            {
                Identify(hwnd);
                continue;
            }
            if (info == null) continue;
            var app = _pinned.Find(p => Matches(p, info)) ?? _running.Find(r => Matches(r, info));
            if (app == null)
            {
                app = new DockApp
                {
                    Key = "run " + (info.AppId ?? info.ExePath ?? hwnd.ToString(CultureInfo.InvariantCulture)),
                    Target = info.Target, Name = info.Name, AppId = info.AppId, ExePath = info.ExePath, Icon = info.Icon,
                };
                if (_running.Any(r => r.Key == app.Key)) continue;
                _running.Add(app);
            }
            app.Windows.Add(hwnd);
        }
        bool changed = _running.RemoveAll(r => r.Windows.Count == 0) > 0;
        foreach (var a in _pinned.Concat(_running))
        {
            bool active = a.Windows.Contains(foreground);
            if (active != a.Active || !before.TryGetValue(a, out var old) || !old.SequenceEqual(a.Windows)) changed = true;
            a.Active = active;
            if (a.Windows.Count == 0) a.Urgent = false;
            // The window it was waiting for is there: stop hopping.
            if (a.LaunchedAt != 0 && a.Windows.Count > (before.TryGetValue(a, out old) ? old.Count : 0)) a.LaunchedAt = 0;
        }
        if (!changed) return;
        int count = _data.Apps.Count;
        var keys = _data.Apps.Select(a => a.Key).ToList();
        PublishApps();
        if (!keys.SequenceEqual(_data.Apps.Select(a => a.Key))) ArrangeAll();
        else foreach (var d in _docks.Values) d.Apps.Refresh();
    }

    private void Identify(IntPtr hwnd)
    {
        _windowApps[hwnd] = null;
        _firstSeen[hwnd] = ++_seen;
        var cls = WindowQuery.ClassName(hwnd);
        ShellApps.Post(() =>
        {
            var info = ShellApps.DescribeWindow(hwnd, cls);
            Dispatcher.Post(() =>
            {
                if (!_windowApps.ContainsKey(hwnd)) return; // closed in the meantime
                _windowApps[hwnd] = info;
                ScheduleRefresh();
            });
        });
        // Some programs tell the taskbar who they are only after their window is there.
        Dispatcher.SetTimeout(3000, () =>
        {
            if (!_windowApps.TryGetValue(hwnd, out var first) || first == null || _stopped) return;
            ShellApps.Post(() =>
            {
                var info = ShellApps.DescribeWindow(hwnd, cls);
                if (info.AppId == first.AppId) return;
                Dispatcher.Post(() =>
                {
                    if (!_windowApps.ContainsKey(hwnd)) return;
                    _windowApps[hwnd] = info;
                    ScheduleRefresh();
                });
            });
        });
    }

    // =====================================================================================
    // Visibility: nothing may cover a game or a film
    // =====================================================================================

    /// <summary>Told by the window manager after every layout pass.</summary>
    public void SetManagedFullscreen(Node output, bool fullscreen)
    {
        if (fullscreen ? _managedFullscreen.Add(output) : _managedFullscreen.Remove(output)) UpdateVisibility();
    }

    private static bool Covers(IntPtr hwnd, Rect monitor)
    {
        if (!User32.IsWindow(hwnd) || !User32.IsWindowVisible(hwnd) || User32.IsIconic(hwnd) || WindowQuery.IsCloaked(hwnd)) return false;
        var r = WindowQuery.FrameRect(hwnd);
        return r.Left <= monitor.Left && r.Top <= monitor.Top && r.Right >= monitor.Right && r.Bottom >= monitor.Bottom;
    }

    private void UpdateVisibility()
    {
        if (_docks.Count == 0) return;
        var fg = User32.GetForegroundWindow();
        // The desktop, the Start menu or Task View cover the screen too, but they are no reason to hide.
        if (fg != 0 && !Win32Window.IsOwnWindow(fg) && WindowQuery.Pid(fg) != WindowQuery.OwnPid && _wm.Options.ManageOnly == null &&
            !WindowRules.IsSystemClass(WindowQuery.ClassName(fg)))
        {
            var r = WindowQuery.FrameRect(fg);
            if (_wm.OutputAt(r.CenterX, r.CenterY) is { } on)
            {
                if (Covers(fg, on.OutputRect)) _covering[on] = fg;
                else _covering.Remove(on);
            }
        }
        foreach (var (o, dock) in _docks)
        {
            if (_covering.TryGetValue(o, out var hwnd) && !Covers(hwnd, o.OutputRect)) _covering.Remove(o);
            dock.SetShown(!_managedFullscreen.Contains(o) && !_covering.ContainsKey(o));
        }
    }

    // =====================================================================================
    // Things that are looked at regularly
    // =====================================================================================

    private void Poll()
    {
        if (_stopped || !Enabled) return;
        _taskbar.Enforce();
        UpdateVisibility();
        int n = _polls++;
        if (_polling || n % 2 != 0) return;
        bool wallpaper = n % 20 == 0; // slideshows
        _polling = true;
        ShellApps.Post(() =>
        {
            var state = SystemStatus.Query();
            Dispatcher.Post(() =>
            {
                _polling = false;
                if (state == _data.System) return;
                bool sameSize = (state.Battery < 0) == (_data.System.Battery < 0);
                _data.System = state;
                if (!sameSize) ArrangeAll();
                else foreach (var d in _docks.Values) d.Tray.Refresh();
            });
        });
        if (wallpaper) UpdateBackdrops();
    }

    private void ScheduleMinute()
    {
        var now = DateTime.Now;
        _minuteTimer = Dispatcher.SetTimeout(60_000 - now.Second * 1000 - now.Millisecond + 20, () =>
        {
            ScheduleMinute();
            // The date may have become wider.
            ArrangeAll();
        });
    }

    /// <summary>The picture behind the glass, when the wallpaper, a monitor or the dock's size changed.</summary>
    public void UpdateBackdrops()
    {
        if (_docks.Count == 0) return;
        var places = _docks.Select(d => (Output: d.Key, Monitor: d.Key.OutputRect, Area: BackdropArea(d.Value.View))).ToList();
        var screen = _wm.Tree.Outputs.Select(o => o.OutputRect).Aggregate((a, b) =>
            new Rect(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom)));
        var oldKey = _backdropKey;
        ShellApps.Post(() =>
        {
            var pictures = new List<(Node, Backdrop)>();
            var sources = places.Select(p => Wallpaper.Find(p.Monitor)).ToList();
            var key = string.Join('|', places.Zip(sources, (p, s) => $"{p.Area};{s}"));
            if (key == oldKey) return;
            for (int i = 0; i < places.Count; i++)
                pictures.Add((places[i].Output, Wallpaper.Render(sources[i]!, places[i].Monitor, screen, places[i].Area, 4, blur: true)));
            Dispatcher.Post(() =>
            {
                _backdropKey = key;
                foreach (var (o, picture) in pictures)
                {
                    if (!_docks.TryGetValue(o, out var dock)) continue;
                    dock.View.Backdrop = picture;
                    foreach (var p in dock.Panels) p.Refresh();
                }
            });
        });
    }

    internal static Rect BackdropArea(DockView v) => new(v.Area.Left, v.PanelTop - v.S(24), v.Area.Right, v.Area.Bottom);

    // =====================================================================================
    // Clicks
    // =====================================================================================

    public void Click(DockApp app, bool newInstance)
    {
        if (newInstance || app.Windows.Count == 0)
        {
            Launch(app);
            return;
        }
        var fg = User32.GetForegroundWindow();
        if (!app.Windows.Contains(fg))
        {
            // The window of this program that was used last; minimized ones only when there is no other.
            Activate(app.Windows.Find(w => !User32.IsIconic(w)) is var w && w != 0 ? w : app.Windows[0]);
            return;
        }
        if (app.Windows.Count == 1)
        {
            User32.ShowWindowAsync(fg, C.SW_MINIMIZE);
            return;
        }
        // The next window of the same program.
        var order = app.Windows.OrderBy(h => _firstSeen.GetValueOrDefault(h)).ToList();
        Activate(order[(order.IndexOf(fg) + 1) % order.Count]);
    }

    private void Launch(DockApp app)
    {
        if (app.Target.Length == 0) return;
        app.LaunchedAt = Environment.TickCount64;
        // It may show the window of a running instance instead of a new one: don't hop forever.
        var target = app.Target;
        foreach (var d in _docks.Values) d.Apps.Refresh();
        ShellApps.Post(() =>
        {
            uint pid = ShellApps.Launch(target);
            Dispatcher.Post(() =>
            {
                if (pid != 0) _wm.RememberExec(pid);
            });
        });
    }

    private void Activate(IntPtr hwnd)
    {
        if (_wm.Windows.ContainsKey(hwnd))
            _wm.RunCommand($"[id={((long)hwnd).ToString(CultureInfo.InvariantCulture)}] focus", fromUser: false);
        else WindowOps.Focus(hwnd);
    }

    public void AppMenu(DockApp app, int x, int y)
    {
        var menu = new PopupMenu();
        var windows = app.Windows.ToList();
        menu.Header(app.Name);
        menu.Separator();
        foreach (var h in windows.Take(12))
        {
            var title = WindowQuery.Title(h);
            menu.Add(title.Length > 0 ? title : app.Name, () => Activate(h), isChecked: h == User32.GetForegroundWindow());
        }
        menu.Separator();
        if (app.Target.Length > 0) menu.Add(L.T(windows.Count > 0 ? "New window" : "Open"), () => Launch(app));
        if (app.Pinned)
        {
            menu.Add(L.T("Unpin from the dock"), () => SavePins(_pinned.Where(p => p != app)));
            int i = _pinned.IndexOf(app);
            if (i > 0) menu.Add(L.T("Move left"), () => MovePin(app, -1));
            if (i < _pinned.Count - 1) menu.Add(L.T("Move right"), () => MovePin(app, 1));
        }
        else if (app.Target.Length > 0)
        {
            menu.Add(L.T("Pin to the dock"), () => SavePins(_pinned.Append(app)));
        }
        if (windows.Count > 0)
        {
            menu.Separator();
            menu.Add(L.T(windows.Count > 1 ? "Close all windows" : "Close window"), () => windows.ForEach(WindowOps.Close));
        }
        ShowMenu(menu, x, y);
    }

    private void MovePin(DockApp app, int by)
    {
        var list = _pinned.ToList();
        int i = list.IndexOf(app);
        list.RemoveAt(i);
        list.Insert(Math.Clamp(i + by, 0, list.Count), app);
        SavePins(list);
    }

    public void DockMenu(int x, int y)
    {
        var menu = new PopupMenu();
        menu.Add(L.T("Dock settings…"), () => _wm.OpenSettings("dock"), isDefault: true);
        menu.Add(L.T("Task Manager"), OpenTaskManager);
        menu.Separator();
        if (Config.HideTaskbar && OwnsShell) menu.Add(L.T("Show the Windows taskbar"), () => TaskbarCommand("toggle"), isChecked: _taskbarForced);
        menu.Add(L.T("Hide the dock"), () =>
        {
            Command("hide");
            _wm.Notify("Mozaic", L.T("The dock is hidden. To bring it back: \"Show the dock\" in Mozaic's menu, or the command: dock show"));
        });
        ShowMenu(menu, x, y);
    }

    public void StatusMenu(int x, int y)
    {
        var menu = new PopupMenu();
        menu.Add(L.T("Sound settings"), () => Open("ms-settings:sound"));
        menu.Add(L.T("Volume mixer"), () => Open("ms-settings:apps-volume"));
        menu.Add(L.T("Network settings"), () => Open("ms-settings:network"));
        ShowMenu(menu, x, y);
    }

    private void ShowMenu(PopupMenu menu, int x, int y)
    {
        // Above the panel, like the menus of the taskbar.
        var dock = _docks.Values.FirstOrDefault(d => d.View.Area.Contains(x, Math.Min(y, d.View.Area.Bottom - 1)));
        if (dock != null) y = dock.View.PanelTop - dock.View.S(4);
        if (!menu.Show(_wm.MainHandle, x, y)) _wm.RequestFocusSync(false);
    }

    private static void Open(string target) => ShellApps.Post(() => ShellApps.Launch(target));

    public void OpenTaskManager() => _wm.RunCommand("exec taskmgr.exe", fromUser: false);

    // The Windows key itself opens the Start menu, wherever the taskbar is.
    public void OpenStart(bool contextMenu)
    {
        if (contextMenu) WindowOps.SendKeys(C.VK_LWIN, 'X');
        else WindowOps.SendKeys(C.VK_LWIN);
    }

    public void OpenQuickSettings() => WindowOps.SendKeys(C.VK_LWIN, 'A');
    public void OpenCalendar() => WindowOps.SendKeys(C.VK_LWIN, 'N');

    public void ChangeVolume(int steps)
    {
        const int volumeDown = 0xAE, volumeUp = 0xAF;
        for (int i = 0; i < Math.Min(Math.Abs(steps), 10); i++) WindowOps.SendKeys(steps > 0 ? volumeUp : volumeDown);
        Dispatcher.SetTimeout(150, () => { _polls = 1; Poll(); _polls = 2; Poll(); });
    }

    // =====================================================================================
    // Commands
    // =====================================================================================

    /// <summary>dock show|hide|toggle</summary>
    public string? Command(string arg)
    {
        bool? hide = arg switch { "show" => false, "hide" => true, "toggle" or "" => !_hidden, _ => null };
        if (hide == null) return "usage: dock show|hide|toggle";
        if (hide == _hidden) return null;
        _hidden = hide.Value;
        _wm.OnDockChanged();
        return null;
    }

    public bool IsHidden => _hidden;

    /// <summary>taskbar show|hide|toggle: the Windows taskbar, until the next start.</summary>
    public string? TaskbarCommand(string arg)
    {
        bool? show = arg switch { "show" => true, "hide" => false, "toggle" or "" => !_taskbarForced, _ => null };
        if (show == null) return "usage: taskbar show|hide|toggle";
        if (show == _taskbarForced) return null;
        _taskbarForced = show.Value;
        _wm.OnDockChanged();
        return null;
    }

    // =====================================================================================
    // Leaving
    // =====================================================================================

    /// <summary>Brings the Windows taskbar back. Cannot block.</summary>
    public void RestoreTaskbar()
    {
        if (OwnsShell && _taskbar.Hidden) _taskbar.Set(false);
    }

    /// <param name="keepTaskbarHidden">Mozaic restarts: the next instance takes over, nothing should flicker.</param>
    public void Stop(bool keepTaskbarHidden)
    {
        if (_stopped) return;
        _stopped = true;
        Dispatcher.ClearTimer(ref _refreshTimer);
        Dispatcher.ClearTimer(ref _pollTimer);
        Dispatcher.ClearTimer(ref _minuteTimer);
        _clock.Dispose();
        _tray?.Stop();
        _tray = null;
        foreach (var d in _docks.Values) d.Destroy();
        _docks.Clear();
        if (!keepTaskbarHidden) RestoreTaskbar();
    }

    // =====================================================================================
    // Diagnostics
    // =====================================================================================

    public void Write(Utf8JsonWriter w)
    {
        w.WriteStartObject();
        w.WriteBoolean("enabled", Enabled);
        w.WriteBoolean("taskbar_hidden", _taskbar.Hidden);
        w.WriteStartArray("docks");
        foreach (var (o, d) in _docks)
        {
            w.WriteStartObject();
            w.WriteString("output", o.Name);
            w.WriteBoolean("visible", d.Visible);
            w.WriteBoolean("glass", d.View.Backdrop != null);
            w.WriteNumber("icon_size", d.View.IconSize);
            w.WriteStartArray("panels");
            foreach (var p in d.Panels)
            {
                var (l, r) = p.Extent;
                w.WriteStartObject();
                w.WriteString("name", p == d.Apps ? "apps" : p == d.Graphs ? "graphs" : "tray");
                w.WriteNumber("handle", (long)p.Handle);
                TreeJson.WriteRect(w, "rect", new Rect((int)l, d.View.PanelTop, (int)Math.Ceiling(r), d.View.PanelBottom));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("graphs");
            foreach (var g in d.Graphs.Kinds) w.WriteStringValue(g);
            w.WriteEndArray();
            w.WriteStartArray("icons");
            foreach (var (key, rect) in d.Apps.Icons())
            {
                w.WriteStartObject();
                w.WriteString("key", key);
                TreeJson.WriteRect(w, "rect", rect);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("tray_icons");
            foreach (var (item, rect) in d.Tray.Icons())
            {
                w.WriteStartObject();
                w.WriteString("tip", item.Tip);
                TreeJson.WriteRect(w, "rect", rect);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("apps");
        foreach (var a in _data.Apps)
        {
            w.WriteStartObject();
            w.WriteString("key", a.Key);
            w.WriteString("name", a.Name);
            w.WriteString("app_id", a.AppId);
            w.WriteString("exe", a.ExePath);
            w.WriteBoolean("pinned", a.Pinned);
            w.WriteBoolean("active", a.Active);
            w.WriteBoolean("icon", a.Icon != null);
            w.WriteNumber("windows", a.Windows.Count);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("tray");
        foreach (var t in _data.Tray)
        {
            w.WriteStartObject();
            w.WriteString("tip", t.Tip);
            w.WriteString("process", t.Process);
            w.WriteNumber("version", t.Version);
            w.WriteBoolean("hidden", t.Hidden);
            w.WriteBoolean("icon", t.Icon != null);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }
}

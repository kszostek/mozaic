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
/// The side columns of all monitors, the calendars behind them and the month and day they show. Main thread only.
/// </summary>
internal sealed class SideManager : ISideActions
{
    private readonly WindowManager _wm;
    private readonly SideData _data;
    private readonly CalendarService _calendars;
    private readonly FrameClock _clock;
    private readonly BackdropLoader _backdrops;
    private readonly Dictionary<Node, SideColumn> _columns = new();
    private readonly Dictionary<Node, Rect> _strips = new();
    private bool? _shown; // from the command "sidebar", until the config says something else
    private bool _configured, _stopped;
    private nuint _pollTimer;
    private int _polls, _lookup;

    public SideManager(WindowManager wm)
    {
        _wm = wm;
        _backdrops = new BackdropLoader(wm);
        _configured = Config.Enabled;
        _data = new SideData { GetConfig = () => wm.Config, GetSkin = () => wm.Skin, Graph = kind => wm.Perf.Get(kind), Actions = this };
        _data.Selected = _data.Today;
        _data.Month = FirstOf(_data.Today);
        _calendars = new CalendarService(wm.Options.DataDir);
        _calendars.Changed += OnCalendars;
        _clock = new FrameClock(OnFrame);
    }

    private SidebarConfig Config => _wm.Config.Sidebar;

    public bool Enabled => !_stopped && (_shown ?? Config.Enabled);
    public bool ShowsGraphs => Enabled && Config.Has("graphs") && Config.Graphs.Count > 0;

    private static DateTime FirstOf(DateTime day) => new(day.Year, day.Month, 1);

    // =====================================================================================
    // Monitors and the strip that belongs to the column
    // =====================================================================================

    /// <summary>The config was read again: what it says about showing the column counts more than an earlier command.</summary>
    public void OnReload()
    {
        if (Config.Enabled != _configured) _shown = null;
        _configured = Config.Enabled;
        if (Enabled) _calendars.Refresh(Config.Refresh);
    }

    private bool Wants(Node output)
    {
        if (!Enabled || Config.Show.Count == 0) return false;
        var outs = Config.Outputs;
        if (outs.Count == 0) return output.Primary || _wm.Tree.Outputs.Count == 1;
        return outs.Any(o => o == "*" || o.Equals("all", StringComparison.OrdinalIgnoreCase) || (o == "primary" && output.Primary) || _wm.Tree.FindOutput(o) == output);
    }

    /// <summary>What is left for the windows of a monitor (<paramref name="area"/> is already without bar and dock).</summary>
    public Rect Reserve(Node output, Rect area)
    {
        _strips.Remove(output);
        int width = SideView.StripWidth(Config, output.Dpi);
        // The windows need room too.
        if (!Wants(output) || area.Width - width < 480 * output.Dpi / 96) return area;
        bool left = Config.Position == "left";
        _strips[output] = left ? area with { Right = area.Left + width } : area with { Left = area.Right - width };
        return left ? area with { Left = area.Left + width } : area with { Right = area.Right - width };
    }

    /// <summary>Creates and places the columns, after the monitors or the config changed.</summary>
    public void SyncOutputs()
    {
        if (_stopped) return;
        foreach (var o in _columns.Keys.Where(o => !_strips.ContainsKey(o) || !_wm.Tree.Outputs.Contains(o)).ToList())
        {
            _columns[o].Destroy();
            _columns.Remove(o);
        }
        foreach (var o in _wm.Tree.Outputs)
        {
            if (!_strips.TryGetValue(o, out var strip)) continue;
            if (!_columns.TryGetValue(o, out var column)) _columns[o] = column = new SideColumn(new SideView { Data = _data });
            column.View.Area = strip;
            column.View.Dpi = o.Dpi;
            column.Arrange();
        }
        if (_columns.Count == 0)
        {
            Dispatcher.ClearTimer(ref _pollTimer);
            return;
        }
        UpdateBackdrops();
        UpdateVisibility();
        if (_pollTimer != 0) return;
        // It just appeared.
        _pollTimer = Dispatcher.SetInterval(1000, Poll);
        UpdateNow();
        LookUp();
        _calendars.Tick(Config.Refresh);
    }

    private bool OnFrame()
    {
        long now = Environment.TickCount64;
        bool more = false;
        foreach (var c in _columns.Values) more |= c.Frame(now);
        return more;
    }

    public void RequestFrame() => _clock.Request();

    public void RefreshGraphs(bool audio)
    {
        foreach (var c in _columns.Values)
        {
            if (!c.Shown || c.Graphs.Kinds.Count == 0) continue;
            if (audio) c.Graphs.RefreshAudio();
            else c.Graphs.Refresh();
        }
    }

    public void OnWinEvent(uint ev, IntPtr hwnd)
    {
        if (_columns.Count == 0) return;
        if (ev == C.EVENT_SYSTEM_FOREGROUND || (ev == C.EVENT_OBJECT_LOCATIONCHANGE && _wm.Cover.Concerns(hwnd))) UpdateVisibility();
    }

    public void UpdateVisibility()
    {
        if (_columns.Count == 0) return;
        _wm.Cover.Update();
        foreach (var (o, c) in _columns) c.SetShown(!_wm.Cover.IsCovered(o));
    }

    private void UpdateBackdrops()
    {
        if (_wm.Skin != null) return; // only glass shows what is behind it
        _backdrops.Update(_columns.Select(c => (c.Key, BackdropArea(c.Value.View))).ToList(), (o, picture) =>
        {
            if (!_columns.TryGetValue(o, out var column)) return;
            column.View.Backdrop = picture;
            foreach (var p in column.Panels) p.Refresh();
        });
    }

    internal static Rect BackdropArea(SideView v) => v.Area;

    // =====================================================================================
    // Time and events
    // =====================================================================================

    private void Poll()
    {
        if (_stopped) return;
        UpdateVisibility();
        if (++_polls % 40 == 0) UpdateBackdrops(); // slideshows
        if (DateTime.Now is var now && now.Minute == _data.Now.Minute && now.Date == _data.Today) return;
        UpdateNow();
        foreach (var c in _columns.Values) c.Events.Refresh();
        // Nothing is downloaded while a game is running.
        if (!_wm.GameMode) _calendars.Tick(Config.Refresh);
    }

    private void UpdateNow()
    {
        var before = _data.Today;
        _data.Now = DateTime.Now;
        if (_data.Today == before) return;
        // After midnight the column follows, unless another day was selected.
        if (_data.Selected == before) Show(_data.Today, FirstOf(_data.Today));
        else RefreshCalendar();
    }

    private void OnCalendars()
    {
        _data.Calendars = _calendars.Count;
        _data.Problems = _calendars.Problems;
        LookUp();
    }

    private void Show(DateTime day, DateTime month)
    {
        if (day != _data.Selected) _data.Events = null;
        (_data.Selected, _data.Month) = (day, month);
        RefreshCalendar();
        LookUp();
    }

    private void RefreshCalendar()
    {
        foreach (var c in _columns.Values)
        {
            c.Calendar.Refresh();
            c.Events.Refresh();
        }
    }

    /// <summary>Finds the events of the visible weeks and of the selected day.</summary>
    private void LookUp()
    {
        if (_columns.Count == 0) return;
        int request = ++_lookup;
        var (from, day) = (_data.FirstVisible, _data.Selected);
        var to = from.AddDays(42);
        bool visible = day >= from && day < to;
        _calendars.Find(from, to, events =>
        {
            if (request != _lookup || _stopped) return;
            _data.Marks = MarksOf(events, from, to);
            if (visible) _data.Events = OnDay(events, day);
            RefreshCalendar();
        });
        if (visible) return;
        _calendars.Find(day, day.AddDays(1), events =>
        {
            if (request != _lookup || _stopped) return;
            _data.Events = OnDay(events, day);
            RefreshCalendar();
        });
    }

    /// <summary>What is there all day comes first, then everything in order (also what began the day before).</summary>
    internal static List<DayEvent> OnDay(IEnumerable<DayEvent> events, DateTime day) =>
        events.Where(e => e.Event.IsOn(day)).OrderByDescending(e => e.Event.AllDay).ThenBy(e => e.Event.Start).ToList();

    internal static Dictionary<DateTime, List<uint>> MarksOf(IEnumerable<DayEvent> events, DateTime from, DateTime to)
    {
        var marks = new Dictionary<DateTime, List<uint>>();
        foreach (var e in events)
        {
            for (var day = e.Event.Start.Date < from ? from : e.Event.Start.Date; day < to && e.Event.IsOn(day); day = day.AddDays(1))
            {
                if (!marks.TryGetValue(day, out var colors)) marks[day] = colors = new List<uint>();
                if (!colors.Contains(e.Color)) colors.Add(e.Color);
            }
        }
        return marks;
    }

    // =====================================================================================
    // Clicks
    // =====================================================================================

    public void SelectDay(DateTime day) =>
        // A day of the next month at the end of the calendar: go there.
        Show(day, day.Month == _data.Month.Month ? _data.Month : FirstOf(day));

    public void ShowMonth(int step)
    {
        if (_data.Month.Year + step / 12 is < 1902 or > 9990) return;
        Show(_data.Selected, _data.Month.AddMonths(step));
    }

    public void GoToToday() => Show(_data.Today, FirstOf(_data.Today));

    public void OpenDay(DateTime day)
    {
        if (_calendars.Count == 0) return;
        Open(string.Create(CultureInfo.InvariantCulture, $"https://calendar.google.com/calendar/r/day/{day.Year}/{day.Month}/{day.Day}"));
    }

    public void ConnectCalendar() => _wm.OpenSettings("sidebar");

    private static void Open(string target) => ShellApps.Post(() => ShellApps.Launch(target));

    public void OpenTaskManager() => _wm.RunCommand("exec taskmgr.exe", fromUser: false);

    public void Menu(int x, int y)
    {
        var menu = new PopupMenu();
        menu.Add(L.T("Side column settings…"), () => _wm.OpenSettings("sidebar"), isDefault: true);
        menu.Separator();
        menu.Add(L.T("Go to today"), GoToToday);
        if (_calendars.Count > 0)
        {
            menu.Add(L.T("Open Google Calendar"), () => OpenDay(_data.Selected));
            menu.Add(L.T("Download the events now"), () => _calendars.Refresh(Config.Refresh));
        }
        menu.Separator();
        menu.Add(L.T("Hide the side column"), () => Command("hide"));
        if (!menu.Show(_wm.MainHandle, x, y)) _wm.RequestFocusSync(false);
    }

    /// <summary>sidebar show|hide|toggle|refresh, month next|previous|today, day next|previous|today|2027-01-31</summary>
    public string? Command(string arg)
    {
        const string usage = "usage: sidebar show|hide|toggle|refresh, sidebar month next|previous|today, sidebar day next|previous|today|<yyyy-mm-dd>";
        switch (arg)
        {
            case "show" or "on" or "yes": return SetShown(true);
            case "hide" or "off" or "no": return SetShown(false);
            case "toggle" or "": return SetShown(!Enabled);
            case "refresh":
                if (Enabled) _calendars.Refresh(Config.Refresh);
                return null;
            case "month next": ShowMonth(1); return null;
            case "month previous" or "month prev": ShowMonth(-1); return null;
            case "month today" or "day today": GoToToday(); return null;
            case "day next": SelectDay(_data.Selected.AddDays(1)); return null;
            case "day previous" or "day prev": SelectDay(_data.Selected.AddDays(-1)); return null;
        }
        if (arg.StartsWith("day ", StringComparison.Ordinal) &&
            DateTime.TryParseExact(arg[4..], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            Show(day, FirstOf(day));
            return null;
        }
        return usage;
    }

    private string? SetShown(bool shown)
    {
        if (shown == Enabled) return null;
        _shown = shown;
        _wm.OnDockChanged();
        return null;
    }

    public void Stop()
    {
        if (_stopped) return;
        _stopped = true;
        Dispatcher.ClearTimer(ref _pollTimer);
        _clock.Dispose();
        foreach (var c in _columns.Values) c.Destroy();
        _columns.Clear();
    }

    // =====================================================================================
    // Diagnostics
    // =====================================================================================

    /// <summary>get_sidebar: never the addresses of the calendars.</summary>
    public void Write(Utf8JsonWriter w)
    {
        var inv = CultureInfo.InvariantCulture;
        w.WriteStartObject();
        w.WriteBoolean("enabled", Enabled);
        w.WriteString("position", Config.Position);
        w.WriteString("month", _data.Month.ToString("yyyy-MM", inv));
        w.WriteString("selected", _data.Selected.ToString("yyyy-MM-dd", inv));
        w.WriteNumber("calendars", _calendars.Count);
        w.WriteBoolean("ready", _calendars.Ready);
        if (_calendars.UpdatedAt is { } at) w.WriteString("updated", at.ToString("s", inv));
        w.WriteStartArray("problems");
        foreach (var (name, problem) in _calendars.Problems) w.WriteStringValue($"{name}: {problem}");
        w.WriteEndArray();
        w.WriteStartArray("marked_days");
        foreach (var day in _data.Marks.Keys.Order()) w.WriteStringValue(day.ToString("yyyy-MM-dd", inv));
        w.WriteEndArray();
        w.WriteStartArray("columns");
        foreach (var (o, c) in _columns)
        {
            w.WriteStartObject();
            w.WriteString("output", o.Name);
            w.WriteBoolean("visible", c.Visible);
            w.WriteStartArray("panels");
            foreach (var p in c.Panels)
            {
                w.WriteStartObject();
                w.WriteString("name", p.Name);
                w.WriteNumber("handle", (long)p.Handle);
                TreeJson.WriteRect(w, "rect", p.Place);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            if (_data.Selected >= _data.FirstVisible && _data.Selected < _data.FirstVisible.AddDays(42))
                TreeJson.WriteRect(w, "selected_day", c.Calendar.DayOnScreen(_data.Selected));
            w.WriteStartArray("graphs");
            foreach (var g in c.Graphs.Kinds) w.WriteStringValue(g);
            w.WriteEndArray();
            w.WriteStartArray("events");
            foreach (var (e, time, r) in c.Events.Rows())
            {
                w.WriteStartObject();
                w.WriteString("title", e.Event.Title);
                w.WriteString("time", time);
                w.WriteString("calendar", e.Calendar);
                TreeJson.WriteRect(w, "rect", r);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }
}

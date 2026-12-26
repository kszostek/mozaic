using Mozaic.Core;
using Mozaic.Native;

namespace Mozaic.UI;

/// <summary>The dock of one monitor: arranges its glass panels and keeps them in step.</summary>
internal sealed class Dock
{
    private readonly DockView _v;
    private readonly GraphsPanel _graphs;
    private readonly AppsPanel _apps;
    private readonly TrayPanel _tray;
    private readonly DockTip _tip;
    private readonly List<DockPanel> _order = new(); // left to right
    private bool _shown = true;

    public Dock(DockView view)
    {
        _v = view;
        _graphs = new GraphsPanel(view);
        _apps = new AppsPanel(view);
        _tray = new TrayPanel(view);
        _tip = new DockTip(view);
    }

    public DockView View => _v;
    public AppsPanel Apps => _apps;
    public GraphsPanel Graphs => _graphs;
    public TrayPanel Tray => _tray;
    public DockTip Tip => _tip;
    public IReadOnlyList<DockPanel> Panels => _order;
    public bool Shown => _shown;

    private int Gap => _v.S(10);

    /// <summary>Decides what is shown and where, after a change of the config, the programs or the monitor.</summary>
    public void Arrange()
    {
        var cfg = _v.Data.Dock;
        _v.IconSize = _v.S(cfg.IconSize);
        _apps.Sync();
        bool wantsApps = _apps.HasSlots, wantsTray = cfg.Has("tray");
        double available = _v.Area.Width - 2 * _v.S(Math.Max(cfg.Margin, 4));

        // Programs matter most: they may take what the notification area leaves, with smaller icons if necessary.
        double tray = wantsTray ? _tray.RestWidth + Gap : 0;
        while (wantsApps && _v.IconSize > _v.S(20) && _apps.RestWidth + 2 * _apps.MaxGrowth + tray > available) _v.IconSize--;

        _order.Clear();
        var before = new List<DockPanel>();
        var after = new List<DockPanel>();
        bool passedMain = false;
        foreach (var g in cfg.Groups)
        {
            if (g is "start" or "apps") passedMain = true;
            else if (g == "graphs" && cfg.ShowsGraphs) (passedMain ? after : before).Add(_graphs);
            else if (g == "tray") (passedMain ? after : before).Add(_tray);
        }
        // Without programs the last group goes to the right edge.
        if (!wantsApps && before.Count > 1)
        {
            after.Add(before[^1]);
            before.RemoveAt(before.Count - 1);
        }

        // As many graphs as there is room for.
        _graphs.Kinds.Clear();
        if (cfg.ShowsGraphs)
        {
            double main = wantsApps ? _apps.RestWidth + 2 * _apps.MaxGrowth + 2 * Gap : 0, room;
            if (cfg.Align == "center" || !wantsApps)
            {
                room = available - main - tray;
            }
            else
            {
                // The programs stay in the middle, so each side has half of the rest.
                bool sameSide = wantsTray && before.Contains(_graphs) == before.Contains(_tray);
                room = (available - main) / 2 - (sameSide ? tray : 0);
            }
            int n = cfg.Graphs.Count;
            while (n > 0 && _graphs.WidthFor(n) > room) n--;
            _graphs.Kinds.AddRange(cfg.Graphs.Take(n));
        }
        if (_graphs.Kinds.Count == 0)
        {
            before.Remove(_graphs);
            after.Remove(_graphs);
        }

        _order.AddRange(before);
        if (wantsApps) _order.Add(_apps);
        _order.AddRange(after);
        Place(before, after, wantsApps, cfg.Align == "center");
        foreach (var p in new DockPanel[] { _graphs, _apps, _tray })
        {
            p.SetShown(_shown && _order.Contains(p));
            p.Refresh();
        }
    }

    private void Place(List<DockPanel> before, List<DockPanel> after, bool wantsApps, bool together)
    {
        var a = _v.Area;
        int edge = _v.S(Math.Max(_v.Data.Dock.Margin, 4));
        if (together)
        {
            double x = a.Left + (a.Width - _order.Sum(p => p.RestWidth) - (_order.Count - 1) * Gap) / 2;
            foreach (var p in _order)
            {
                p.MoveTo(Math.Round(x));
                x += p.RestWidth + Gap;
            }
            return;
        }
        double left = a.Left + edge, right = a.Right - edge;
        foreach (var p in before)
        {
            p.MoveTo(left);
            left += p.RestWidth + Gap;
        }
        for (int i = after.Count - 1; i >= 0; i--)
        {
            right -= after[i].RestWidth;
            after[i].MoveTo(Math.Round(right));
            right -= Gap;
        }
        if (!wantsApps) return;
        // In the middle of the monitor, unless a neighbor needs the room.
        double w = _apps.RestWidth, growth = _apps.MaxGrowth, min = left + growth, max = right - w - growth;
        double centered = a.Left + (a.Width - w) / 2;
        _apps.MoveTo(Math.Round(max < min ? (left + right - w) / 2 : Math.Clamp(centered, min, max)));
    }

    public void SetShown(bool shown)
    {
        if (shown == _shown) return;
        _shown = shown;
        foreach (var p in _order) p.SetShown(shown);
        if (!shown) _tip.Update(null);
    }

    /// <summary>One frame; true while something moves.</summary>
    public bool Frame(long now)
    {
        if (!_shown) return false;
        bool more = false;
        // The programs first: their neighbors make room when they grow.
        if (_order.Contains(_apps))
        {
            more |= _apps.Frame(now);
            if (_v.Data.Dock.Align == "center")
            {
                var (l, r) = _apps.Extent;
                int at = _order.IndexOf(_apps), dl = (int)Math.Round(l - _apps.Left), dr = (int)Math.Round(r - _apps.Left - _apps.RestWidth);
                for (int i = 0; i < _order.Count; i++)
                    if (i != at) _order[i].Shift(i < at ? Math.Min(0, dl) : Math.Max(0, dr));
            }
            else
            {
                foreach (var p in _order) p.Shift(0);
            }
        }
        foreach (var p in _order)
            if (p != _apps) more |= p.Frame(now);
        _tip.Update(_order.Select(p => p.Tip).FirstOrDefault(t => t != null));
        return more;
    }

    public void Destroy()
    {
        _tip.Destroy();
        _graphs.Destroy();
        _apps.Destroy();
        _tray.Destroy();
    }

    /// <summary>Which of the dock's windows are there (tests).</summary>
    public bool Visible => _order.Any(p => p.IsAlive && User32.IsWindowVisible(p.Handle));
}

using Mozaic.Core;
using Mozaic.Native;

namespace Mozaic.UI;

/// <summary>The side column of one monitor: arranges its panels below each other.</summary>
internal sealed class SideColumn
{
    private readonly SideView _v;
    private readonly List<SidePanel> _order = new(); // top to bottom
    private bool _shown = true;

    public SideColumn(SideView view)
    {
        _v = view;
        Graphs = new SideGraphs(view);
        Calendar = new SideCalendar(view);
        Events = new SideEvents(view);
    }

    public SideView View => _v;
    public SideGraphs Graphs { get; }
    public SideCalendar Calendar { get; }
    public SideEvents Events { get; }
    public IReadOnlyList<SidePanel> Panels => _order;
    public bool Shown => _shown;
    public bool Visible => _order.Any(p => p.IsAlive && User32.IsWindowVisible(p.Handle));

    private SidePanel[] All => new SidePanel[] { Graphs, Calendar, Events };

    /// <summary>Decides what is shown and where, after a change of the config or the monitor.</summary>
    public void Arrange()
    {
        var side = _v.Side;
        var area = _v.Inside;
        int gap = _v.S(8);
        bool calendar = side.Has("calendar"), events = side.Has("events");
        int calendarHeight = SideCalendar.HeightFor(_v);

        // On a low monitor the calendar goes first, then the graphs that no longer fit.
        int rest = area.Height;
        if (events) rest -= SideEvents.MinHeight(_v) + gap;
        if (calendar && calendarHeight > rest) calendar = false;
        if (calendar) rest -= calendarHeight + gap;
        Graphs.Kinds.Clear();
        if (side.Has("graphs"))
        {
            int n = side.Graphs.Count;
            while (n > 0 && Graphs.HeightFor(n) > rest) n--;
            Graphs.Kinds.AddRange(side.Graphs.Take(n));
        }
        int graphsHeight = Graphs.HeightFor(Graphs.Kinds.Count);

        _order.Clear();
        foreach (var part in side.Show)
        {
            if (part == "graphs" && graphsHeight > 0) _order.Add(Graphs);
            else if (part == "calendar" && calendar) _order.Add(Calendar);
            else if (part == "events") _order.Add(Events);
        }
        // The events get everything that is left.
        int eventsHeight = area.Height - (_order.Contains(Graphs) ? graphsHeight + gap : 0) - (calendar ? calendarHeight + gap : 0);
        int top = area.Top;
        foreach (var p in _order)
        {
            int height = p == Graphs ? graphsHeight : p == Calendar ? calendarHeight : eventsHeight;
            p.MoveTo(Rect.FromSize(area.Left, top, area.Width, height));
            top += height + gap;
        }
        foreach (var p in All)
        {
            p.SetShown(_shown && _order.Contains(p));
            p.Refresh();
        }
    }

    public void SetShown(bool shown)
    {
        if (shown == _shown) return;
        _shown = shown;
        foreach (var p in _order) p.SetShown(shown);
    }

    /// <summary>One frame; true while something moves.</summary>
    public bool Frame(long now)
    {
        bool more = false;
        if (_shown)
            foreach (var p in _order) more |= p.Frame(now);
        return more;
    }

    public void Destroy()
    {
        foreach (var p in All) p.Destroy();
    }
}

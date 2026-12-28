using System.Globalization;
using Mozaic.Calendars;
using Mozaic.Core;
using Mozaic.Native;
using Mozaic.Platform;
using Mozaic.Status;

namespace Mozaic.UI;

/// <summary>What happens on the selected day: a list that scrolls when it is longer than the panel.</summary>
internal sealed class SideEvents : SidePanel
{
    private const int HeadHeight = 34;

    private sealed record Row(DayEvent Event, string Time, int Top, int Height);

    private readonly List<Row> _rows = new();
    private double _scroll, _scrollGoal;
    private long _last;
    private int _hover = -1; // a row, or -2 = the date, -3 = the link
    private DateTime _day;
    private Rect _link;

    public SideEvents(SideView view) : base(view, "events") { }

    /// <summary>Less than this is no use.</summary>
    public static int MinHeight(SideView v) => v.S(130);

    private int Pad => V.S(9);

    /// <summary>The part with the events, in the surface.</summary>
    private Rect List
    {
        get
        {
            var r = Inside;
            int foot = V.Data.Problems.Count > 0 ? V.S(24) : 0;
            return new Rect(r.Left + Pad, r.Top + V.S(9 + HeadHeight), r.Right - Pad, r.Bottom - V.S(8) - foot);
        }
    }

    private int ContentHeight => _rows.Count == 0 ? 0 : _rows[^1].Top + _rows[^1].Height;
    private double MaxScroll => Math.Max(0, ContentHeight - List.Height);

    private IntPtr TimeFont => V.Font(8, C.FW_SEMIBOLD);
    private IntPtr TitleFont => V.Font(9.5, C.FW_SEMIBOLD);
    private IntPtr PlaceFont => V.Font(8, C.FW_NORMAL);
    private int TextLeft => V.S(14);
    private int TextWidth => List.Width - TextLeft - V.S(10);

    /// <summary>"14:00 – 15:30", or where the event continues on another day.</summary>
    public static string TimeText(DayEvent e, DateTime day)
    {
        var c = CultureInfo.CurrentCulture;
        var (start, end) = (e.Event.Start, e.Event.End);
        bool before = start < day, after = end > day.AddDays(1);
        if (e.Event.AllDay || (before && after)) return L.T("all day");
        if (before) return L.F("until {0}", end.ToString("t", c));
        if (after) return L.F("from {0}", start.ToString("t", c));
        return start == end ? start.ToString("t", c) : start.ToString("t", c) + " – " + end.ToString("t", c);
    }

    private static string TitleOf(DayEvent e) => e.Event.Title.Length > 0 ? e.Event.Title : L.T("(no title)");

    private void Measure()
    {
        _rows.Clear();
        int top = 0;
        foreach (var e in V.Data.Events ?? new List<DayEvent>())
        {
            var time = TimeText(e, V.Data.Selected);
            int h = V.S(12) + TextMask.Get(time, TimeFont).Height + TextMask.Get(TitleOf(e), TitleFont, TextWidth, 2).Height;
            if (e.Event.Location != null) h += TextMask.Get(e.Event.Location, PlaceFont, TextWidth).Height;
            _rows.Add(new Row(e, time, top, h));
            top += h + V.S(5);
        }
    }

    protected override bool Render(long now)
    {
        var d = V.Data;
        double k = V.Scale;
        if (_day != d.Selected)
        {
            _day = d.Selected;
            _scroll = _scrollGoal = 0;
        }
        Measure();
        _scrollGoal = Math.Clamp(_scrollGoal, 0, MaxScroll);
        double dt = _last == 0 ? 16 : Math.Clamp(now - _last, 1, 50);
        _scroll += (_scrollGoal - _scroll) * (1 - Math.Exp(-dt / 45));
        bool moving = Math.Abs(_scrollGoal - _scroll) > 0.5;
        if (!moving) _scroll = _scrollGoal;
        _last = moving ? now : 0;

        var list = List;
        double line = Inside.Top + (9 + HeadHeight - 5) * k;
        DrawGlass(null, () => DrawLine(list.Left + 4 * k, list.Right - 4 * k, line));

        var language = SideData.Language;
        var date = d.Selected.ToString(L.Polish ? "dddd, d MMMM" : "dddd, MMMM d", language);
        date = char.ToUpper(date[0], language) + date[1..];
        var near = (d.Selected - d.Today).Days switch { 0 => L.T("today"), 1 => L.T("tomorrow"), -1 => L.T("yesterday"), _ => "" };
        var nearText = TextMask.Get(near, V.Font(8, C.FW_SEMIBOLD));
        var dateText = TextMask.Get(date, V.Font(10.5, C.FW_SEMIBOLD), list.Width - nearText.Width - V.S(14));
        double cy = Inside.Top + (9 + (HeadHeight - 8) / 2.0) * k;
        Write(dateText, list.Left + V.S(5), cy - dateText.Height / 2.0, _hover == -2 && HasGoogle ? V.Accent : V.Text);
        if (near.Length > 0) Write(nearText, list.Right - V.S(5) - nearText.Width, cy - nearText.Height / 2.0, V.Accent);

        _link = default;
        if (_rows.Count == 0) DrawEmpty(list);
        for (int i = 0; i < _rows.Count; i++) DrawRow(_rows[i], list, i == _hover);
        DrawScrollBar(list);
        if (d.Problems.Count > 0)
        {
            var (name, problem) = d.Problems[0];
            var text = TextMask.Get((name.Length > 0 ? name + ": " : "") + SideData.ProblemText(problem), PlaceFont, list.Width - V.S(10));
            Write(text, list.Left + V.S(5), Inside.Bottom - V.S(26), V.Warning);
        }
        return moving;
    }

    private bool HasGoogle => V.Data.Events?.Any(e => e.Google) == true || V.Data.Calendars > 0;

    private void DrawEmpty(Rect list)
    {
        var d = V.Data;
        bool none = d.Calendars == 0;
        var text = none ? L.T("No calendar is connected yet.") : d.Events == null || d.Calendars < 0 ? L.T("loading…") : L.T("no events");
        var mask = TextMask.Get(text, V.Font(9.5, C.FW_NORMAL), list.Width - V.S(20), 2);
        double cx = (list.Left + list.Right) / 2.0, y = list.Top + Math.Min(V.S(26), Math.Max(0, (list.Height - mask.Height) / 3.0));
        Write(mask, cx - mask.Width / 2.0, y, V.Dim);
        if (!none) return;
        var link = TextMask.Get(L.T("Connect Google Calendar…"), V.Font(9.5, C.FW_SEMIBOLD), list.Width - V.S(28));
        int w = link.Width + V.S(24), h = link.Height + V.S(12);
        _link = Rect.FromSize((int)(cx - w / 2.0), (int)(y + mask.Height + V.S(10)), w, h);
        bool hover = _hover == -3;
        if (V.Skin is { } skin) Neu.Shape(Surface, _link, 9 * V.Scale, hover ? -1 : 1, 3 * V.Scale, skin);
        else Glass.Pill(Surface, _link.Left, _link.Top, _link.Right, _link.Bottom, 9 * V.Scale, 0xFFFFFF, hover ? 0.24 : 0.14);
        WriteCentered(link, cx, (_link.Top + _link.Bottom) / 2.0, V.Accent);
    }

    private void DrawRow(Row row, Rect list, bool hover)
    {
        double k = V.Scale, top = list.Top + row.Top - _scroll, bottom = top + row.Height;
        if (bottom <= list.Top || top >= list.Bottom) return;
        var e = row.Event.Event;
        var now = V.Data.Now;
        bool today = V.Data.Selected == V.Data.Today, current = today && !e.AllDay && e.Start <= now && now < e.End;
        double opacity = today && !e.AllDay && e.End <= now ? 0.5 : 1;
        // Backgrounds are cut off where the list ends.
        double boxTop = Math.Max(top, list.Top), boxBottom = Math.Min(bottom, list.Bottom);
        if (boxBottom - boxTop > 4 * k)
        {
            if (current) Glass.Pill(Surface, list.Left, boxTop, list.Right, boxBottom, 8 * k, V.Visible(row.Event.Color), 0.22);
            if (hover) Highlight(list.Left, boxTop, list.Right, boxBottom, 8 * k);
            double barTop = Math.Max(top + 6 * k, list.Top), barBottom = Math.Min(bottom - 6 * k, list.Bottom);
            if (barBottom > barTop) Glass.Pill(Surface, list.Left + 5 * k, barTop, list.Left + 8.5 * k, barBottom, 1.75 * k, V.Visible(row.Event.Color), opacity);
        }
        double x = list.Left + TextLeft, y = top + 6 * k;
        var time = TextMask.Get(row.Time, TimeFont);
        Write(time, x, y, current ? V.Accent : V.Dim, opacity, list.Top, list.Bottom);
        // With several calendars the color alone is hard to remember: the name, on the right.
        int room = TextWidth - time.Width - V.S(12);
        if (V.Data.Calendars > 1 && row.Event.Calendar.Length > 0 && room > V.S(30))
        {
            var name = TextMask.Get(row.Event.Calendar, PlaceFont, room);
            Write(name, x + TextWidth - name.Width, y, V.Dim, opacity, list.Top, list.Bottom);
        }
        y += time.Height;
        var title = TextMask.Get(TitleOf(row.Event), TitleFont, TextWidth, 2);
        Write(title, x, y, V.Text, opacity, list.Top, list.Bottom);
        y += title.Height;
        if (e.Location != null) Write(TextMask.Get(e.Location, PlaceFont, TextWidth), x, y, V.Dim, opacity, list.Top, list.Bottom);
    }

    private void DrawScrollBar(Rect list)
    {
        if (MaxScroll <= 0) return;
        double k = V.Scale, height = Math.Max(18 * k, list.Height * (double)list.Height / ContentHeight), top = list.Top + (list.Height - height) * _scroll / MaxScroll;
        Glass.Pill(Surface, list.Right + 2 * k, top, list.Right + 5 * k, top + height, 1.5 * k, V.Dim, 0.6);
    }

    /// <summary>A thin line below the date that fades out at both ends.</summary>
    private unsafe void DrawLine(double left, double right, double y)
    {
        int row = (int)Math.Round(y), thick = Math.Max(1, (int)Math.Round(V.Scale));
        for (int x = (int)left; x < right; x++)
        {
            double a = Math.Sin(Math.Clamp((x + 0.5 - left) / (right - left), 0, 1) * Math.PI) * 0.32;
            for (int n = 0; n < thick && row + n < Surface.Height; n++)
            {
                ref uint p = ref Surface.Bits[(row + n) * Surface.Width + x];
                p = PixelImage.Over(Neu.Premultiplied(V.Dim, a), p);
            }
        }
    }

    /// <summary>The events and where they are on the screen (tests).</summary>
    public IEnumerable<(DayEvent Event, string Time, Rect Rect)> Rows() =>
        _rows.Select(r => (r.Event, r.Time, Rect.FromSize(Origin.X + List.Left, (int)(Origin.Y + List.Top + r.Top - _scroll), List.Width, r.Height)));

    private int HitTest(int x, int y)
    {
        var (lx, ly) = Local(x, y);
        var list = List;
        if (_link.Contains(lx, ly)) return -3;
        if (ly >= list.Bottom && V.Data.Problems.Any(p => p.Problem is CalendarProblem.SignIn or CalendarProblem.BadClient or CalendarProblem.NotEnabled)) return -3;
        if (ly < list.Top) return -2;
        return list.Contains(lx, ly) ? _rows.FindIndex(r => ly >= list.Top + r.Top - _scroll && ly < list.Top + r.Top + r.Height - _scroll) : -1;
    }

    protected override void OnMove(int x, int y)
    {
        int hit = HitTest(x, y);
        if (hit == _hover) return;
        _hover = hit;
        Refresh();
    }

    protected override void OnLeave()
    {
        _hover = -1;
        Refresh();
    }

    protected override void OnWheel(int steps)
    {
        _scrollGoal = Math.Clamp(_scrollGoal - steps * V.S(48), 0, MaxScroll);
        Refresh();
    }

    protected override void OnButton(uint msg, int x, int y)
    {
        if (msg != C.WM_LBUTTONUP)
        {
            base.OnButton(msg, x, y);
            return;
        }
        int hit = HitTest(x, y);
        if (hit == -3) V.Data.Actions?.ConnectCalendar();
        else if ((hit == -2 && HasGoogle) || (hit >= 0 && _rows[hit].Event.Google)) V.Data.Actions?.OpenDay(V.Data.Selected);
    }
}

using System.Globalization;
using Mozaic.Core;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>A month: today and the selected day stand out, days with events have dots in the colors of the calendars.</summary>
internal sealed class SideCalendar : SidePanel
{
    private const int Weeks = 6, HeadHeight = 30, NamesHeight = 20, RowHeight = 34, MaxDots = 3;

    private enum Part { None, Previous, Next, Title, Day }

    private (Part Part, DateTime Day) _hover;

    public SideCalendar(SideView view) : base(view, "calendar") { }

    public static int HeightFor(SideView v) => 2 * v.S(9) + v.S(HeadHeight) + v.S(NamesHeight) + Weeks * v.S(RowHeight);

    private int Pad => V.S(9);
    private int NumbersWidth => V.Side.WeekNumbers ? V.S(26) : 0;

    private Rect Head
    {
        get
        {
            var r = Inside;
            return new Rect(r.Left + Pad, r.Top + Pad, r.Right - Pad, r.Top + Pad + V.S(HeadHeight));
        }
    }

    private Rect Arrow(bool next)
    {
        var h = Head;
        int size = V.S(26), right = h.Right - (next ? 0 : size + V.S(4));
        return Rect.FromSize(right - size, h.Top, size, size);
    }

    /// <summary>One of the 42 days, in the surface.</summary>
    private Rect Cell(int i)
    {
        var r = Inside;
        double left = r.Left + Pad + NumbersWidth, width = (r.Right - Pad - left) / 7;
        int top = Head.Bottom + V.S(NamesHeight) + i / 7 * V.S(RowHeight);
        return new Rect((int)Math.Round(left + i % 7 * width), top, (int)Math.Round(left + (i % 7 + 1) * width), top + V.S(RowHeight));
    }

    public Rect DayOnScreen(DateTime day) => Cell((day - V.Data.FirstVisible).Days).Offset(Origin.X, Origin.Y);

    protected override bool Render(long now)
    {
        DrawGlass();
        var d = V.Data;
        var language = SideData.Language;
        var skin = V.Skin;
        double k = V.Scale;

        var head = Head;
        var title = d.Month.ToString("MMMM yyyy", language);
        title = char.ToUpper(title[0], language) + title[1..];
        var name = TextMask.Get(title, V.Font(11.5, C.FW_SEMIBOLD), Arrow(false).Left - head.Left - V.S(4));
        Write(name, head.Left + V.S(5), head.Top + (V.S(26) - name.Height) / 2.0, _hover.Part == Part.Title ? V.Accent : V.Text);
        DrawArrow(Arrow(false), "\uE76B", _hover.Part == Part.Previous);
        DrawArrow(Arrow(true), "\uE76C", _hover.Part == Part.Next);

        var names = language.DateTimeFormat.AbbreviatedDayNames;
        var small = V.Font(8, C.FW_SEMIBOLD);
        for (int i = 0; i < 7; i++)
        {
            var c = Cell(i);
            WriteCentered(TextMask.Get(names[((int)d.WeekStart + i) % 7].TrimEnd('.'), small), (c.Left + c.Right) / 2.0, head.Bottom + V.S(NamesHeight) / 2.0 - k, V.Dim);
        }

        IntPtr normal = V.Font(10, C.FW_NORMAL), bold = V.Font(10, C.FW_BOLD);
        for (int i = 0; i < 7 * Weeks; i++)
        {
            var day = d.FirstVisible.AddDays(i);
            var c = Cell(i);
            if (NumbersWidth > 0 && i % 7 == 0)
            {
                // The week a row belongs to is the one its Thursday is in.
                var thursday = day.AddDays(((int)DayOfWeek.Thursday - (int)day.DayOfWeek + 7) % 7);
                WriteCentered(TextMask.Get(ISOWeek.GetWeekOfYear(thursday).ToString(CultureInfo.InvariantCulture), V.Font(7.5, C.FW_NORMAL)),
                    Inside.Left + Pad + NumbersWidth / 2.0 - 2 * k, c.CenterY - 3 * k, V.Dim, 0.8);
            }
            bool today = day == d.Today, selected = day == d.Selected, here = day.Month == d.Month.Month;
            double cx = (c.Left + c.Right) / 2.0, half = Math.Min(c.Width / 2.0 - 1.5 * k, 19 * k), top = c.Top + 1.5 * k, bottom = c.Bottom - 1.5 * k, radius = 9 * k;
            uint ink = here ? V.Text : V.Dim;
            double opacity = here ? 1 : 0.6;
            if (here && !today && day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) ink = GraphRenderer.Mix(V.Text, V.Dim, 0.55);
            if (skin != null)
            {
                var p = skin.Palette;
                if (today) Neu.Shape(Surface, cx - half, top, cx + half, bottom, radius, selected ? -1 : 1, 3 * k, skin, p.Accent);
                else if (selected) Neu.Shape(Surface, cx - half, top, cx + half, bottom, radius, -1, 3 * k, skin);
            }
            else if (today)
            {
                Glass.Pill(Surface, cx - half, top, cx + half, bottom, radius, V.Accent, 0.92);
            }
            if (selected && (skin == null || today))
            {
                // A ring around the selected day.
                uint ring = today ? SideView.On(skin?.Palette.Accent ?? V.Accent) : V.Accent;
                Ring(cx - half, top, cx + half, bottom, radius, 1.6 * k, ring, today ? 0.55 : 0.95);
            }
            if (_hover.Part == Part.Day && _hover.Day == day && !today) Highlight(cx - half, top, cx + half, bottom, radius);
            if (today) (ink, opacity) = (SideView.On(skin?.Palette.Accent ?? V.Accent), 1);
            else if (selected && skin != null) ink = V.Accent;

            var number = TextMask.Get(day.Day.ToString(CultureInfo.InvariantCulture), today || selected ? bold : normal);
            double cy = (top + bottom) / 2 - 3 * k;
            if (today) number.Draw(Surface, cx - number.Width / 2.0, cy - number.Height / 2.0, ink);
            else WriteCentered(number, cx, cy, ink, opacity);

            if (!d.Marks.TryGetValue(day, out var marks)) continue;
            int dots = Math.Min(marks.Count, MaxDots);
            double size = 4 * k, step = 6 * k, x = cx - (dots - 1) * step / 2, y = bottom - 5.5 * k;
            for (int n = 0; n < dots; n++, x += step)
                Glass.Pill(Surface, x - size / 2, y - size / 2, x + size / 2, y + size / 2, size / 2, today ? ink : V.Visible(marks[n]), here || today ? 1 : 0.55);
        }
        return false;
    }

    private void DrawArrow(Rect r, string glyph, bool hover)
    {
        if (V.Skin is { } skin) Neu.Shape(Surface, r, 8 * V.Scale, hover ? -1 : 1, 2.5 * V.Scale, skin);
        else if (hover) Highlight(r.Left, r.Top, r.Right, r.Bottom, 8 * V.Scale);
        var icon = TextMask.Get(glyph, Fonts.Get("Segoe Fluent Icons", 8.5, V.Dpi, C.FW_NORMAL));
        WriteCentered(icon, (r.Left + r.Right) / 2.0, (r.Top + r.Bottom) / 2.0, hover ? V.Accent : V.Text);
    }

    private unsafe void Ring(double left, double top, double right, double bottom, double radius, double width, uint rgb, double opacity)
    {
        double cx = (left + right) / 2, cy = (top + bottom) / 2, hw = (right - left) / 2 - radius, hh = (bottom - top) / 2 - radius;
        for (int y = Math.Max(0, (int)top - 1); y < Math.Min(Surface.Height, bottom + 2); y++)
        {
            for (int x = Math.Max(0, (int)left - 1); x < Math.Min(Surface.Width, right + 2); x++)
            {
                double qx = Math.Abs(x + 0.5 - cx) - hw, qy = Math.Abs(y + 0.5 - cy) - hh;
                double dist = Math.Min(Math.Max(qx, qy), 0) + Math.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0)) - radius;
                double a = Math.Clamp(0.5 - dist, 0, 1) * Math.Clamp(dist + width + 0.5, 0, 1) * opacity;
                if (a <= 0.004) continue;
                ref uint p = ref Surface.Bits[y * Surface.Width + x];
                p = PixelImage.Over(Neu.Premultiplied(rgb, a), p);
            }
        }
    }

    private (Part, DateTime) HitTest(int x, int y)
    {
        var (lx, ly) = Local(x, y);
        if (Arrow(false).Contains(lx, ly)) return (Part.Previous, default);
        if (Arrow(true).Contains(lx, ly)) return (Part.Next, default);
        if (Head.Contains(lx, ly)) return (Part.Title, default);
        for (int i = 0; i < 7 * Weeks; i++)
            if (Cell(i).Contains(lx, ly)) return (Part.Day, V.Data.FirstVisible.AddDays(i));
        return default;
    }

    protected override void OnMove(int x, int y)
    {
        var hit = HitTest(x, y);
        if (hit == _hover) return;
        _hover = hit;
        Refresh();
    }

    protected override void OnLeave()
    {
        _hover = default;
        Refresh();
    }

    protected override void OnWheel(int steps) => V.Data.Actions?.ShowMonth(-Math.Sign(steps));

    protected override void OnButton(uint msg, int x, int y)
    {
        var (part, day) = HitTest(x, y);
        // The second click of a double click on an arrow counts too.
        if (msg is C.WM_LBUTTONDOWN or C.WM_LBUTTONDBLCLK)
        {
            if (part == Part.Previous) V.Data.Actions?.ShowMonth(-1);
            else if (part == Part.Next) V.Data.Actions?.ShowMonth(1);
            else if (part == Part.Title) V.Data.Actions?.GoToToday();
            else if (part == Part.Day && msg == C.WM_LBUTTONDBLCLK) V.Data.Actions?.OpenDay(day);
            else if (part == Part.Day) V.Data.Actions?.SelectDay(day);
            _hover = HitTest(x, y);
        }
        else base.OnButton(msg, x, y);
    }
}

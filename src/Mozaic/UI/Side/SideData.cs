using System.Globalization;
using Mozaic.Calendars;
using Mozaic.Core;
using Mozaic.Core.Config;
using Mozaic.Core.Neumorphism;
using Mozaic.Status;

namespace Mozaic.UI;

/// <summary>What the panels of the side column ask for when they are clicked.</summary>
internal interface ISideActions
{
    void RequestFrame();
    void OpenTaskManager();
    void SelectDay(DateTime day);
    void ShowMonth(int step);
    void GoToToday();
    /// <summary>The day in Google Calendar, in the browser.</summary>
    void OpenDay(DateTime day);
    void ConnectCalendar();
    void Menu(int x, int y);
}

/// <summary>Everything the side columns show. Owned by the main thread.</summary>
internal sealed class SideData
{
    public required Func<MozaicConfig> GetConfig { get; init; }
    public required Func<NeuSkin?> GetSkin { get; init; }
    public required Func<string, GraphData?> Graph { get; init; }
    public ISideActions? Actions { get; init; }

    public DateTime Now { get; set; } = DateTime.Now;
    public DateTime Today => Now.Date;
    /// <summary>First day of the month in the calendar.</summary>
    public DateTime Month { get; set; }
    public DateTime Selected { get; set; }
    /// <summary>The colors of the calendars with something on a day (for the visible weeks).</summary>
    public Dictionary<DateTime, List<uint>> Marks { get; set; } = new();
    /// <summary>What happens on the selected day; null while it is being looked up for the first time.</summary>
    public List<DayEvent>? Events { get; set; }
    /// <summary>How many calendars are set up; -1 until that is known.</summary>
    public int Calendars { get; set; } = -1;
    public IReadOnlyList<(string Name, CalendarProblem Problem)> Problems { get; set; } = Array.Empty<(string, CalendarProblem)>();

    /// <summary>Names of months and days in the language of Mozaic (which Windows region is set doesn't matter).</summary>
    public static CultureInfo Language { get; } = CultureInfo.GetCultureInfo(L.Polish ? "pl-PL" : "en-US");

    public DayOfWeek WeekStart => GetConfig().Sidebar.WeekStart ?? CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;

    /// <summary>The first day in the calendar: six weeks are visible.</summary>
    public DateTime FirstVisible => Month.AddDays(-(((int)Month.DayOfWeek - (int)WeekStart + 7) % 7));

    public static string ProblemText(CalendarProblem p) => L.T(p switch
    {
        CalendarProblem.BadAddress => "the address is not valid",
        CalendarProblem.NoConnection => "no connection",
        CalendarProblem.NotFound => "there is no calendar at this address",
        CalendarProblem.NoCalendar => "the address does not lead to a calendar",
        CalendarProblem.TooLarge => "the calendar is too large",
        CalendarProblem.SignIn or CalendarProblem.BadClient => "sign in again (settings)",
        CalendarProblem.NotEnabled => "not switched on in the Google project",
        _ => "",
    });
}

/// <summary>Size and place of one side column (one monitor).</summary>
internal sealed class SideView : GlassView
{
    /// <summary>To the edge of the screen and the bar; towards the windows it is <see cref="InnerMargin"/>.</summary>
    private const int Margin = 8, InnerMargin = 2;

    public required SideData Data { get; init; }
    public override MozaicConfig Config => Data.GetConfig();
    public override NeuSkin? Skin => Data.GetSkin();
    public SidebarConfig Side => Config.Sidebar;

    public override GlassStyle Style => base.Style with { Radius = 14 * Scale, Sheen = 34 * Scale };

    /// <summary>Width of the strip windows must leave free.</summary>
    public static int StripWidth(SidebarConfig c, int dpi) => (int)Math.Round((c.Width + Margin + InnerMargin) * dpi / 96.0);

    /// <summary>The part of the area the panels fill.</summary>
    public Rect Inside => new(
        Area.Left + S(Side.Position == "left" ? Margin : InnerMargin), Area.Top + S(Margin),
        Area.Right - S(Side.Position == "left" ? InnerMargin : Margin), Area.Bottom - S(Margin));

    // Ink, on the glass and on the material of the skin.
    public uint Text => Skin?.Palette.Text ?? Config.Dock.Colors.Text;
    public uint Dim => Skin?.Palette.Dim ?? GraphRenderer.Mix(Config.Dock.Colors.Text, Config.Dock.Colors.Background, 0.38);
    public uint Accent => Skin?.Palette.AccentText ?? Config.Dock.Colors.Indicator;
    public uint Warning => Skin?.Palette.Urgent ?? Config.Dock.Colors.Urgent;
    /// <summary>Text on something filled with the color.</summary>
    public static uint On(uint color) => NeuPalette.Luminance(color) > 0.42 ? 0x10182Au : 0xFFFFFFu;

    /// <summary>The color of a calendar, so that it can be seen on the panel.</summary>
    public uint Visible(uint color) => Skin is { } s ? NeuPalette.Readable(color, s.Palette.Base, 2) : GraphRenderer.Mix(color, 0xFFFFFF, 0.18);
}

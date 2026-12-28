namespace Mozaic.Core.Config;

/// <summary>
/// The column at the side of the screen: performance graphs, below them a calendar and the events of the selected
/// day. Windows never cover it, like the bar and the dock.
/// </summary>
public sealed class SidebarConfig
{
    public static readonly string[] AllParts = { "graphs", "calendar", "events" };

    public bool Enabled { get; set; }
    /// <summary>"left" or "right".</summary>
    public string Position { get; set; } = "right";
    /// <summary>Width of the panels in pixels at 100% scaling.</summary>
    public int Width { get; set; } = 320;
    /// <summary>What it shows, top to bottom.</summary>
    public List<string> Show { get; set; } = new(AllParts);
    public List<string> Graphs { get; set; } = new(BarConfig.AllGraphs);
    /// <summary>Height of one graph in pixels at 100% scaling.</summary>
    public int GraphHeight { get; set; } = 54;
    /// <summary>First day of the week in the calendar, or null for the one of the Windows region.</summary>
    public DayOfWeek? WeekStart { get; set; }
    /// <summary>Numbers of the weeks at the side of the calendar.</summary>
    public bool WeekNumbers { get; set; }
    /// <summary>How often the calendars are downloaded, in minutes.</summary>
    public int Refresh { get; set; } = 15;
    /// <summary>Monitors with the column: empty = the primary one, "*" = all.</summary>
    public List<string> Outputs { get; } = new();

    public bool Has(string part) => Show.Contains(part);
    public bool ShowsGraphs => Enabled && Has("graphs") && Graphs.Count > 0;
}

/// <summary>What Mozaic does while a game is running in fullscreen.</summary>
public sealed class GameModeConfig
{
    public static readonly string[] AllPauses = { "shortcuts", "animations", "graphs", "lights" };

    /// <summary>Notices games by itself; without that only the command "game_mode" switches it.</summary>
    public bool Auto { get; set; } = true;
    /// <summary>What is switched off while playing.</summary>
    public List<string> Pause { get; set; } = new(AllPauses);
    /// <summary>Programs that are always games when they are fullscreen (file names, "witcher3.exe").</summary>
    public List<string> Games { get; } = new();
    /// <summary>Programs that never are.</summary>
    public List<string> NotGames { get; } = new();
}

namespace Mozaic.Core.Config;

public sealed class DockColors
{
    /// <summary>Tint of the glass; how strong it is comes from <see cref="DockConfig.Opacity"/>.</summary>
    public uint Background { get; set; } = 0x0E1624;
    public uint Text { get; set; } = 0xF2F6FC;
    /// <summary>The light under running applications.</summary>
    public uint Indicator { get; set; } = 0x5CC8FF;
    /// <summary>The light under applications that want attention.</summary>
    public uint Urgent { get; set; } = 0xFF8A3D;
}

/// <summary>A program pinned to the dock: a shortcut, an executable or shell:AppsFolder\&lt;app id&gt;.</summary>
public sealed record DockPin(string Target, string? Name = null);

/// <summary>
/// The glass dock at the bottom of the screen: Start button, pinned and running programs, performance
/// graphs and the notification area. It replaces the Windows taskbar.
/// </summary>
public sealed class DockConfig
{
    public static readonly string[] AllGroups = { "graphs", "start", "apps", "tray" };

    public bool Enabled { get; set; } = true;
    /// <summary>What the dock shows, left to right. The Start button always sits next to the programs.</summary>
    public List<string> Groups { get; set; } = new(AllGroups);
    /// <summary>"spread": programs in the middle, the other groups at the edges; "center": everything together.</summary>
    public string Align { get; set; } = "spread";
    /// <summary>Icon size in pixels at 100% scaling.</summary>
    public int IconSize { get; set; } = 48;
    /// <summary>Size of the icon under the mouse in percent (100 = no magnification).</summary>
    public int Magnify { get; set; } = 170;
    /// <summary>Opacity of the glass tint in percent.</summary>
    public int Opacity { get; set; } = 55;
    /// <summary>Distance from the bottom edge of the screen in pixels at 100% scaling.</summary>
    public int Margin { get; set; } = 8;
    /// <summary>Hides the Windows taskbar on all monitors while Mozaic runs.</summary>
    public bool HideTaskbar { get; set; } = true;
    /// <summary>Also show running programs that are not pinned.</summary>
    public bool ShowRunning { get; set; } = true;
    public bool Clock { get; set; } = true;
    /// <summary>Monitors with a dock: empty = the primary one, "*" = all.</summary>
    public List<string> Outputs { get; } = new();
    /// <summary>Pinned programs; empty = the ones pinned to the Windows taskbar.</summary>
    public List<DockPin> Pins { get; } = new();
    /// <summary>Executables whose notification area icons are not shown.</summary>
    public List<string> TrayIgnore { get; set; } = new();
    public List<string> Graphs { get; set; } = new(BarConfig.AllGraphs);
    public int GraphWidth { get; set; } = 120;
    public DockColors Colors { get; } = new();

    public bool Has(string group) => Enabled && Groups.Contains(group);
    public bool ShowsGraphs => Has("graphs") && Graphs.Count > 0;
}

using Mozaic.Core;
using Mozaic.Core.Config;
using Mozaic.Platform;
using Mozaic.Status;

namespace Mozaic.UI;

/// <summary>One icon among the dock's programs: pinned, running or both.</summary>
internal sealed class DockApp
{
    /// <summary>Stays the same as long as the icon is on the dock.</summary>
    public required string Key { get; init; }
    public bool Pinned { get; init; }
    /// <summary>What starts the program (a shortcut, an executable or shell:AppsFolder\id).</summary>
    public string Target { get; set; } = "";
    public string Name { get; set; } = "";
    public string? AppId { get; set; }
    public string? ExePath { get; set; }
    public PixelImage? Icon { get; set; }
    /// <summary>Its windows, most recently used first.</summary>
    public List<IntPtr> Windows { get; } = new();
    public bool Active { get; set; }
    public bool Urgent { get; set; }
    /// <summary>When it was started from the dock and has no window yet (the icon hops), else 0.</summary>
    public long LaunchedAt { get; set; }
}

/// <summary>What the panels ask for when they are clicked.</summary>
internal interface IDockActions
{
    void Click(DockApp app, bool newInstance);
    void AppMenu(DockApp app, int x, int y);
    void DockMenu(int x, int y);
    void OpenStart(bool contextMenu);
    void OpenQuickSettings();
    void OpenCalendar();
    void StatusMenu(int x, int y);
    void ChangeVolume(int steps);
    void OpenTaskManager();
    void RequestFrame();
}

/// <summary>Everything the docks show. Owned by the main thread.</summary>
internal sealed class DockData
{
    public required Func<MozaicConfig> GetConfig { get; init; }
    public required Func<string, GraphData?> Graph { get; init; }
    public IDockActions? Actions { get; init; }
    public List<DockApp> Apps { get; } = new();
    public IReadOnlyList<TrayItem> Tray { get; set; } = Array.Empty<TrayItem>();
    public SystemState System { get; set; } = SystemState.Unknown;
    public PixelImage StartIcon { get; } = Glass.StartLogo();
    /// <summary>Where each notification area icon is (told to programs that ask).</summary>
    public Action<TrayItem, Rect>? TrayIconPlaced { get; init; }

    public MozaicConfig Config => GetConfig();
    public DockConfig Dock => Config.Dock;
}

/// <summary>Size and place of one dock (one monitor).</summary>
internal sealed class DockView
{
    public required DockData Data { get; init; }
    /// <summary>The part of the monitor the dock belongs to; it sits at its lower edge.</summary>
    public Rect Area { get; set; }
    public int Dpi { get; set; } = 96;
    public Backdrop? Backdrop { get; set; }
    /// <summary>Smaller than configured when there are too many programs for the monitor.</summary>
    public int IconSize { get; set; } = 48;
    /// <summary>Nothing is put on the screen: the pictures are only rendered (--render-dock).</summary>
    public bool Headless { get; init; }

    public double Scale => Dpi / 96.0;
    public int S(double v) => (int)Math.Round(v * Dpi / 96.0);

    // Above and below the icons: room for the glass edge, and for the lamps and the reflection.
    private const int RoomAbove = 8, RoomBelow = 13;

    public int PanelBottom => Area.Bottom - S(Data.Dock.Margin);
    public int PanelTop => PanelBottom - PanelHeight;
    public int PanelHeight => S(Data.Dock.IconSize + RoomAbove + RoomBelow);
    /// <summary>Lower edge of the icons.</summary>
    public int Baseline => PanelBottom - S(RoomBelow) - (S(Data.Dock.IconSize) - IconSize) / 2;
    public int ShadowRoom => (int)Math.Ceiling(Glass.ShadowRoom * Scale);

    public GlassStyle Style => new(Data.Dock.Colors.Background, Data.Dock.Opacity / 100.0, 20 * Scale, Scale);

    /// <summary>Height of the strip at the bottom of the monitor that windows must leave free.</summary>
    public static int StripHeight(DockConfig c, int dpi) =>
        (int)Math.Round((c.IconSize + RoomAbove + RoomBelow + c.Margin + Math.Min(c.Margin, 4)) * dpi / 96.0);

    public IntPtr Font(double points, int weight) => Fonts.Get(Data.Config.Font.Family, points, Dpi, weight);
}

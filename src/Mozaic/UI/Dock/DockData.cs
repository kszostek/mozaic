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
    /// <summary>The neumorphic skin, or null for the glass.</summary>
    public required Func<NeuSkin?> GetSkin { get; init; }
    public NeuSkin? Skin => GetSkin();

    private readonly PixelImage _glassLogo = Glass.StartLogo();
    private PixelImage? _plainLogo;
    private uint _plainLogoColor;

    public PixelImage StartIcon
    {
        get
        {
            if (Skin is not { } skin) return _glassLogo;
            if (_plainLogo != null && _plainLogoColor == skin.Palette.Accent) return _plainLogo;
            _plainLogoColor = skin.Palette.Accent;
            return _plainLogo = Glass.StartLogo(_plainLogoColor);
        }
    }

    /// <summary>Where each notification area icon is (told to programs that ask).</summary>
    public Action<TrayItem, Rect>? TrayIconPlaced { get; init; }

    public MozaicConfig Config => GetConfig();
    public DockConfig Dock => Config.Dock;
}

/// <summary>Size and place of one dock (one monitor). It sits at the lower edge of its area.</summary>
internal sealed class DockView : GlassView
{
    public required DockData Data { get; init; }
    public override MozaicConfig Config => Data.Config;
    public override NeuSkin? Skin => Data.Skin;
    /// <summary>Smaller than configured when there are too many programs for the monitor.</summary>
    public int IconSize { get; set; } = 48;

    // Above and below the icons: room for the glass edge, and for the lamps and the reflection.
    private const int RoomAbove = 8, RoomBelow = 13;

    public int PanelBottom => Area.Bottom - S(Data.Dock.Margin);
    public int PanelTop => PanelBottom - PanelHeight;
    public int PanelHeight => S(Data.Dock.IconSize + RoomAbove + RoomBelow);
    /// <summary>Lower edge of the icons.</summary>
    public int Baseline => PanelBottom - S(RoomBelow) - (S(Data.Dock.IconSize) - IconSize) / 2;

    /// <summary>Height of the strip at the bottom of the monitor that windows must leave free.</summary>
    public static int StripHeight(DockConfig c, int dpi) =>
        (int)Math.Round((c.IconSize + RoomAbove + RoomBelow + c.Margin + Math.Min(c.Margin, 4)) * dpi / 96.0);
}

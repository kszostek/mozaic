namespace Mozaic.Core.Neumorphism;

/// <summary>
/// The "neumorphism { }" block: everything Mozaic draws looks like it is pressed out of, or into, one soft
/// material. Used when the config says "skin neumorphism".
/// </summary>
public sealed class NeumorphismConfig
{
    public const uint LightBackground = 0xE3E8EF, DarkBackground = 0x2A2F38;

    /// <summary>"auto" (like Windows), "light" or "dark". A <see cref="Background"/> of its own wins over it.</summary>
    public string Theme { get; set; } = "auto";
    /// <summary>Color of the material; null = the one of the theme. Its shadows and texts are derived from it.</summary>
    public uint? Background { get; set; }
    /// <summary>Color of what is active; null = the client.focused indicator color.</summary>
    public uint? Accent { get; set; }
    /// <summary>How far things rise and sink, in pixels at 100% scaling.</summary>
    public int Depth { get; set; } = 6;
    /// <summary>Strength of the light and the shadows in percent.</summary>
    public int Intensity { get; set; } = 60;
    /// <summary>Corner radius of the plates the windows sit on, in pixels at 100% scaling.</summary>
    public int Radius { get; set; } = 16;
    /// <summary>Width of the material around every window, in pixels at 100% scaling.</summary>
    public int Bezel { get; set; } = 7;
    /// <summary>What the windows without the focus look like: "recessed" or "flat".</summary>
    public string Inactive { get; set; } = "recessed";
    /// <summary>A thin line in the accent color around the active window.</summary>
    public bool AccentLine { get; set; } = true;
    /// <summary>The material also covers the desktop (off: the wallpaper stays visible between the windows).</summary>
    public bool Desk { get; set; } = true;
    /// <summary>Windows rise and sink smoothly when the focus moves.</summary>
    public bool Animation { get; set; } = true;
}

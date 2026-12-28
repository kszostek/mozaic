using Mozaic.Core.Config;
using Mozaic.Core.Neumorphism;

namespace Mozaic.Settings;

/// <summary>The skin and the "neumorphism" block of the config.</summary>
public sealed partial class SettingsModel
{
    private const string NeuBlock = "neumorphism";

    public static List<Option> SkinOptions { get; } = new()
    {
        new("classic", L.T("Classic")),
        new("neumorphism", L.T("Neumorphism")),
    };

    public string Skin
    {
        get => Parsed.Skin;
        set
        {
            SetRaw("skin", value);
            OnPropertyChanged(nameof(IsSoft));
            OnPropertyChanged(nameof(IsClassic));
        }
    }

    public bool IsSoft => Parsed.Skin == "neumorphism";
    public bool IsClassic => !IsSoft;

    public static List<Option> SoftThemeOptions { get; } = new()
    {
        new("auto", L.T("Like Windows")),
        new("light", L.T("Light")),
        new("dark", L.T("Dark")),
        new("custom", L.T("Own color")),
    };

    public string SoftTheme
    {
        get => Parsed.Neumorphism.Background != null ? "custom" : Parsed.Neumorphism.Theme;
        set
        {
            // An own color starts with the one that is shown now.
            if (value == "custom") Doc.Set("background", Hex(SoftBackground), NeuBlock);
            else if (Parsed.Neumorphism.Background != null) Doc.Set("background", "auto", NeuBlock);
            if (value != "custom") Doc.Set("theme", value, NeuBlock);
            Touch(nameof(SoftTheme));
            OnPropertyChanged(nameof(SoftBackground));
            OnPropertyChanged(nameof(SoftOwnBackground));
        }
    }

    public bool SoftOwnBackground => Parsed.Neumorphism.Background != null;
    public uint SoftBackground { get => Soft.PaletteOf(Parsed).Base; set => SetRaw("background", Hex(value), NeuBlock); }

    public bool SoftOwnAccent
    {
        get => Parsed.Neumorphism.Accent != null;
        set
        {
            SetRaw("accent", value ? Hex(SoftAccent) : "auto", NeuBlock);
            OnPropertyChanged(nameof(SoftAccent));
        }
    }

    public uint SoftAccent { get => Soft.PaletteOf(Parsed).Accent; set => SetRaw("accent", Hex(value), NeuBlock); }

    public int SoftDepth { get => Parsed.Neumorphism.Depth; set => SetRaw("depth", Inv(value), NeuBlock); }
    public int SoftIntensity { get => Parsed.Neumorphism.Intensity; set => SetRaw("intensity", Inv(value), NeuBlock); }
    public int SoftRadius { get => Parsed.Neumorphism.Radius; set => SetRaw("radius", Inv(value), NeuBlock); }
    public int SoftBezel { get => Parsed.Neumorphism.Bezel; set => SetRaw("bezel", Inv(value), NeuBlock); }

    public static List<Option> SoftInactiveOptions { get; } = new()
    {
        new("recessed", L.T("Recessed")),
        new("flat", L.T("Flat")),
    };

    public string SoftInactive { get => Parsed.Neumorphism.Inactive; set => SetRaw("inactive", value, NeuBlock); }
    public bool SoftAccentLine { get => Parsed.Neumorphism.AccentLine; set => SetBool("accent_line", value, NeuBlock); }
    public bool SoftDesk { get => Parsed.Neumorphism.Desk; set => SetBool("desk", value, NeuBlock); }
    public bool SoftAnimation { get => Parsed.Neumorphism.Animation; set => SetBool("animation", value, NeuBlock); }
}

namespace Mozaic.Core.Neumorphism;

/// <summary>All colors of the neumorphic skin, derived from the color of the material. Colors are 0xRRGGBB.</summary>
public sealed record NeuPalette
{
    /// <summary>The material.</summary>
    public required uint Base { get; init; }
    public required bool IsDark { get; init; }
    /// <summary>Color and opacity of the light that falls on edges facing the top left.</summary>
    public required uint Light { get; init; }
    public required double LightOpacity { get; init; }
    /// <summary>Color and opacity of the shadow on the other side.</summary>
    public required uint Shadow { get; init; }
    public required double ShadowOpacity { get; init; }
    public required uint Text { get; init; }
    /// <summary>Text that matters less.</summary>
    public required uint Dim { get; init; }
    public required uint Accent { get; init; }
    /// <summary>The accent color, darkened or lightened until it can be read on the material.</summary>
    public required uint AccentText { get; init; }
    public required uint Urgent { get; init; }

    /// <summary>The bottom of a recess: a bit darker than the material around it.</summary>
    public uint Floor => Mix(Base, Shadow, IsDark ? 0.22 : 0.07);

    public static NeuPalette Create(NeumorphismConfig c, uint accentFallback, uint urgent, bool systemIsDark)
    {
        uint back = c.Background ?? ((c.Theme == "dark" || (c.Theme != "light" && systemIsDark)) ? NeumorphismConfig.DarkBackground : NeumorphismConfig.LightBackground);
        double l = Luminance(back), strength = Math.Clamp(c.Intensity, 10, 100) / 60.0;
        bool dark = l < 0.25;
        // Light on a light material has to be almost white to be seen at all; on a dark one a breath is enough.
        double bright = Math.Clamp((l - 0.02) / 0.6, 0, 1);
        uint accent = c.Accent ?? accentFallback;
        uint ink = dark ? Mix(0xFFFFFF, back, 0.14) : Mix(0x10182A, back, 0.16);
        return new NeuPalette
        {
            Base = back,
            IsDark = dark,
            Light = 0xFFFFFF,
            LightOpacity = Math.Clamp((0.075 + 0.80 * bright * bright) * strength, 0, 1),
            Shadow = ShadowOf(back),
            ShadowOpacity = Math.Clamp((dark ? 0.62 : 0.50) * strength, 0, 0.95),
            Text = Readable(ink, back, 7),
            Dim = Readable(Mix(ink, back, 0.42), back, 3),
            Accent = accent,
            AccentText = Readable(accent, back, 3.6),
            Urgent = Readable(Mix(urgent, 0xFF3030, 0.35), back, 3),
        };
    }

    /// <summary>A dark version of the material with a bit more color: shadows on a colored thing are never gray.</summary>
    private static uint ShadowOf(uint c)
    {
        double r = (c >> 16) & 0xFF, g = (c >> 8) & 0xFF, b = c & 0xFF, avg = (r + g + b) / 3;
        uint Ch(double v) => (uint)Math.Clamp(Math.Round((avg + (v - avg) * 4) * 0.44), 0, 255);
        return Luminance(c) < 0.25 ? Mix(0x000000, c, 0.12) : (Ch(r) << 16) | (Ch(g) << 8) | Ch(b);
    }

    public static uint Mix(uint a, uint b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        uint Ch(int s) => (uint)(((a >> s) & 0xFF) * (1 - t) + ((b >> s) & 0xFF) * t + 0.5);
        return (Ch(16) << 16) | (Ch(8) << 8) | Ch(0);
    }

    /// <summary>Relative luminance (WCAG), 0..1.</summary>
    public static double Luminance(uint c)
    {
        static double Lin(uint v)
        {
            double x = v / 255.0;
            return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin((c >> 16) & 0xFF) + 0.7152 * Lin((c >> 8) & 0xFF) + 0.0722 * Lin(c & 0xFF);
    }

    /// <summary>Contrast ratio (WCAG), 1..21.</summary>
    public static double Contrast(uint a, uint b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>
    /// <paramref name="color"/>, moved towards white or black (whatever helps more) until its contrast on
    /// <paramref name="background"/> is at least <paramref name="ratio"/>, or as high as it gets.
    /// </summary>
    public static uint Readable(uint color, uint background, double ratio)
    {
        uint goal = Contrast(0xFFFFFF, background) > Contrast(0x000000, background) ? 0xFFFFFFu : 0x000000u;
        for (int i = 0; i <= 20; i++)
        {
            uint c = Mix(color, goal, i / 20.0);
            if (Contrast(c, background) >= ratio) return c;
        }
        return goal;
    }
}

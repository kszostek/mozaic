using Microsoft.Win32;
using Mozaic.Core;
using Mozaic.Core.Config;
using Mozaic.Core.Neumorphism;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>The neumorphic skin that is in use: its colors, and sizes in pixels at 100% scaling. Compared by value.</summary>
internal sealed record NeuSkin
{
    public required NeuPalette Palette { get; init; }
    public required int Depth { get; init; }
    public required int Radius { get; init; }
    public required int Bezel { get; init; }
    /// <summary>Corner radius of the openings the windows show through.</summary>
    public required int OpeningRadius { get; init; }
    public required bool Recessed { get; init; }
    public required bool AccentLine { get; init; }
    public required bool Desk { get; init; }
    public required bool Animation { get; init; }

    public static NeuSkin Create(MozaicConfig cfg, bool systemIsDark)
    {
        var n = cfg.Neumorphism;
        // The opening has to cover the corners of the windows, which Windows 11 rounds on its own.
        int windowCorner = cfg.CornerStyle switch { "square" => 0, "small" => 4, _ => 8 };
        return new NeuSkin
        {
            Palette = NeuPalette.Create(n, cfg.Focused.Indicator, cfg.Urgent.Background, systemIsDark),
            Depth = n.Depth,
            Radius = n.Radius,
            Bezel = n.Bezel,
            OpeningRadius = Math.Max(windowCorner, n.Radius - n.Bezel),
            Recessed = n.Inactive == "recessed",
            AccentLine = n.AccentLine,
            Desk = n.Desk,
            Animation = n.Animation,
        };
    }
}

internal static class SystemTheme
{
    /// <summary>Windows is set to dark mode for applications.</summary>
    public static bool IsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is not int light || light == 0;
        }
        catch (Exception)
        {
            return true;
        }
    }
}

/// <summary>Draws raised and recessed things of the neumorphic skin.</summary>
internal static unsafe class Neu
{
    /// <summary>A rounded shape of the given height (1 = raised, 0 = flat, -1 = recessed).</summary>
    public static void Shape(LayeredSurface s, double left, double top, double right, double bottom, double radius, double height, double depth,
        NeuSkin skin, uint? fill = null, double curve = 0) =>
        Draw(s, Relief.Shape(left, top, right, bottom, radius, height, depth, skin.Palette, fill, curve), skin);

    /// <summary>A raised panel of the dock; it may lie on the wallpaper.</summary>
    public static void Panel(LayeredSurface s, double left, double top, double right, double bottom, double radius, double depth, NeuSkin skin, bool afloat) =>
        Draw(s, Relief.Shape(left, top, right, bottom, radius, 1, depth, skin.Palette) with { Afloat = afloat }, skin);

    public static void Shape(LayeredSurface s, Rect r, double radius, double height, double depth, NeuSkin skin, uint? fill = null, double curve = 0) =>
        Shape(s, r.Left, r.Top, r.Right, r.Bottom, radius, height, depth, skin, fill, curve);

    /// <summary>
    /// Sinks what is already drawn inside <paramref name="r"/> (a graph): the corners are cut round and the light and
    /// shadow of a recess fall on it.
    /// </summary>
    public static void Sink(LayeredSurface s, Rect r, double radius, double depth, NeuSkin skin) =>
        Draw(s, new Relief
        {
            Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom, Radius = radius, Height = -1, Depth = depth,
            Fill = skin.Palette.Base, FillOpacity = 1, Ground = r, Hole = r, HoleRadius = radius, HoleShade = 1, HoleLight = 1,
        }, skin);

    public static void Draw(LayeredSurface s, in Relief relief, NeuSkin skin)
    {
        Gdi32.GdiFlush(); // text drawn before must be in the pixels
        relief.Draw(new Span<uint>(s.Bits, s.Width * s.Height), s.Width, 0, 0, skin.Palette);
    }

    /// <summary>A thin vertical groove, soft at both ends.</summary>
    public static void Groove(LayeredSurface s, double x, double top, double bottom, NeuSkin skin, double scale)
    {
        Gdi32.GdiFlush();
        var p = skin.Palette;
        int width = Math.Max(1, (int)Math.Round(scale)), left = (int)Math.Round(x);
        for (int y = Math.Max(0, (int)top); y < Math.Min(s.Height, bottom); y++)
        {
            double a = Math.Sin(Math.Clamp((y + 0.5 - top) / (bottom - top), 0, 1) * Math.PI);
            uint* row = s.Bits + y * s.Width;
            for (int i = 0; i < width; i++)
            {
                int dark = left + i, bright = dark + width;
                if (dark >= 0 && dark < s.Width) row[dark] = PixelImage.Over(Premultiplied(p.Shadow, 0.8 * p.ShadowOpacity * a), row[dark]);
                if (bright >= 0 && bright < s.Width) row[bright] = PixelImage.Over(Premultiplied(p.Light, p.LightOpacity * a), row[bright]);
            }
        }
    }

    /// <summary>A smooth line of the given width with round ends.</summary>
    public static void Line(LayeredSurface s, double x1, double y1, double x2, double y2, double width, uint rgb, double opacity = 1)
    {
        double vx = x2 - x1, vy = y2 - y1, len2 = vx * vx + vy * vy, half = width / 2;
        int left = Math.Max(0, (int)(Math.Min(x1, x2) - half - 1)), right = Math.Min(s.Width, (int)(Math.Max(x1, x2) + half + 2));
        int top = Math.Max(0, (int)(Math.Min(y1, y2) - half - 1)), bottom = Math.Min(s.Height, (int)(Math.Max(y1, y2) + half + 2));
        for (int y = top; y < bottom; y++)
        {
            uint* row = s.Bits + y * s.Width;
            for (int x = left; x < right; x++)
            {
                double px = x + 0.5 - x1, py = y + 0.5 - y1, t = len2 > 0 ? Math.Clamp((px * vx + py * vy) / len2, 0, 1) : 0;
                double dx = px - t * vx, dy = py - t * vy, a = Math.Clamp(half + 0.5 - Math.Sqrt(dx * dx + dy * dy), 0, 1) * opacity;
                if (a > 0.004) row[x] = PixelImage.Over(Premultiplied(rgb, a), row[x]);
            }
        }
    }

    public static uint Premultiplied(uint rgb, double a) =>
        ((uint)(a * 255 + 0.5) << 24) | ((uint)(((rgb >> 16) & 0xFF) * a + 0.5) << 16) | ((uint)(((rgb >> 8) & 0xFF) * a + 0.5) << 8) | (uint)((rgb & 0xFF) * a + 0.5);

    /// <summary>
    /// For windows that paint with GDI: gives <paramref name="draw"/> a buffer filled with the material, where text
    /// (canvas) and relief (surface) can be mixed, and copies it to <paramref name="target"/>.
    /// </summary>
    public static void Paint(Canvas target, NeuSkin skin, Action<Canvas, LayeredSurface> draw)
    {
        using var buffer = new LayeredSurface();
        Paint(target, buffer, skin, draw);
    }

    public static void Paint(Canvas target, LayeredSurface buffer, NeuSkin skin, Action<Canvas, LayeredSurface> draw)
    {
        int w = target.Width, h = target.Height;
        buffer.Resize(w, h);
        Gdi32.GdiFlush();
        new Span<uint>(buffer.Bits, w * h).Fill(0xFF000000 | skin.Palette.Base);
        using (var c = Canvas.Direct(buffer.Hdc, w, h)) draw(c, buffer);
        Gdi32.BitBlt(target.Hdc, 0, 0, w, h, buffer.Hdc, 0, 0, C.SRCCOPY);
    }
}

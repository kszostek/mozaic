using System.Runtime.CompilerServices;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>Colors and size of the glass.</summary>
/// <param name="Sheen">For tall panels: how far down the reflection may reach (0 = to the middle), which is weaker then.</param>
internal readonly record struct GlassStyle(uint Tint, double TintOpacity, double Radius, double Scale, double Sheen = 0);

/// <summary>Draws the glossy panels, lights and soft-edged text of the dock into a <see cref="LayeredSurface"/>.</summary>
internal static unsafe class Glass
{
    /// <summary>Room around a panel for its shadow, in pixels at 100% scaling.</summary>
    public const int ShadowRoom = 10;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Premultiplied(double r, double g, double b, double a) =>
        ((uint)(a * 255 + 0.5) << 24) | ((uint)(r * a + 0.5) << 16) | ((uint)(g * a + 0.5) << 8) | (uint)(b * a + 0.5);

    /// <summary>
    /// A panel of dark glass: the blurred wallpaper behind it, tinted; a bright reflection in the upper half that
    /// ends in a soft arc; light collecting at the bottom; a thin bright rim and a soft shadow. Coordinates are in
    /// the surface; <paramref name="screenX"/>/Y is its top-left corner on the screen. The arc spans
    /// <paramref name="arcHalf"/> pixels to both sides of <paramref name="arcCenter"/> (0 = the panel), and only the
    /// columns from <paramref name="clipLeft"/> to <paramref name="clipRight"/> are drawn.
    /// </summary>
    public static void Panel(LayeredSurface s, double left, double top, double right, double bottom, GlassStyle style,
        Backdrop? backdrop, int screenX, int screenY, double arcCenter = 0, double arcHalf = 0, int clipLeft = 0, int clipRight = int.MaxValue)
    {
        double w = right - left, h = bottom - top;
        if (w < 2 || h < 2) return;
        double k = style.Scale, radius = Math.Min(style.Radius, Math.Min(w, h) / 2);
        if (arcHalf <= 0) (arcCenter, arcHalf) = ((left + right) / 2, w / 2);
        double shadow = ShadowRoom * k;
        int x0 = Math.Max(Math.Max(0, clipLeft), (int)Math.Floor(left - shadow)), x1 = Math.Min(Math.Min(s.Width, clipRight), (int)Math.Ceiling(right + shadow));
        int y0 = Math.Max(0, (int)Math.Floor(top - shadow)), y1 = Math.Min(s.Height, (int)Math.Ceiling(bottom + shadow));
        int n = x1 - x0;
        if (n <= 0) return;

        double tr = (style.Tint >> 16) & 0xFF, tg = (style.Tint >> 8) & 0xFF, tb = style.Tint & 0xFF, op = style.TintOpacity;
        double cx = (left + right) / 2, cy = (top + bottom) / 2, hw = w / 2 - radius, hh = h / 2 - radius;
        var back = new uint[n];
        // Per column: where the reflection ends (a shallow arc).
        var arc = new float[n];
        double sheen = style.Sheen > 0 ? Math.Min(h, 2 * style.Sheen) : h, strength = style.Sheen > 0 ? 0.55 : 1;
        for (int i = 0; i < n; i++)
        {
            double u = Math.Clamp((x0 + i + 0.5 - arcCenter) / arcHalf, -1, 1);
            arc[i] = (float)(top + sheen * (0.44 + 0.07 * (1 - u * u)));
        }
        double rim = 1.1 * k;
        for (int y = y0; y < y1; y++)
        {
            double py = y + 0.5, qy = Math.Abs(py - cy) - hh;
            // The shadow falls a little downwards.
            double sqy = Math.Abs(py - 2.5 * k - cy) - hh;
            uint* row = s.Bits + y * s.Width + x0;
            bool inside = py > top - 1 && py < bottom + 1;
            if (inside) backdrop?.Row(screenY + y, screenX + x0, back);
            double t = Math.Clamp((py - top) / h, 0, 1);
            double rimLight = 0.74 - 0.52 * t;
            for (int i = 0; i < n; i++)
            {
                double px = x0 + i + 0.5, qx = Math.Abs(px - cx) - hw;
                double dist = Distance(qx, qy, radius);
                double cover = inside ? Math.Clamp(0.5 - dist, 0, 1) : 0;
                double r = 0, g = 0, b = 0, a = 0;
                if (cover > 0)
                {
                    if (backdrop != null)
                    {
                        uint c = back[i];
                        r = ((c >> 16) & 0xFF) * (1 - op) + tr * op;
                        g = ((c >> 8) & 0xFF) * (1 - op) + tg * op;
                        b = (c & 0xFF) * (1 - op) + tb * op;
                        a = 1;
                    }
                    else
                    {
                        (r, g, b, a) = (tr, tg, tb, 0.35 + 0.6 * op);
                    }
                    // Reflection above the arc, collected light below it.
                    double above = Math.Clamp(arc[i] - py + 0.5, 0, 1);
                    double upper = (0.42 - 0.28 * Math.Clamp((py - top) / (arc[i] - top), 0, 1)) * strength;
                    double z = Math.Clamp((py - arc[i]) / (bottom - arc[i]), 0, 1);
                    double lower = 0.01 + 0.15 * z * z * z * strength;
                    double white = upper * above + lower * (1 - above);
                    // The rim: bright at the top, fading towards the bottom.
                    double edge = Math.Clamp(dist + rim + 0.5, 0, 1);
                    white = Math.Max(white, edge * rimLight);
                    r += (255 - r) * white;
                    g += (255 - g) * white;
                    b += (255 - b) * white;
                    a = Math.Max(a, white) * cover;
                }
                if (cover < 1)
                {
                    double sd = Distance(qx, sqy, radius);
                    double f = Math.Clamp(1 - sd / (shadow - 2.5 * k), 0, 1);
                    double sa = 0.42 * f * f * (1 - cover);
                    if (sa > 0 || a > 0)
                    {
                        double total = a + sa * (1 - a);
                        if (total > 0.002)
                        {
                            // Black below the glass edge: only the glass part has color.
                            double part = a / total;
                            row[i] = PixelImage.Over(Premultiplied(r * part, g * part, b * part, total), row[i]);
                        }
                    }
                }
                else
                {
                    row[i] = a >= 0.999 ? Premultiplied(r, g, b, 1) : PixelImage.Over(Premultiplied(r, g, b, a), row[i]);
                }
            }
        }
    }

    /// <summary>Light that follows the mouse: strongest at the lower edge of the glass, falling off to the sides.</summary>
    public static void Light(LayeredSurface s, double left, double top, double right, double bottom, double x, double strength, double scale)
    {
        if (strength <= 0.01) return;
        double reach = 75 * scale;
        int x0 = Math.Max(0, (int)Math.Max(left + scale, x - 2.2 * reach)), x1 = Math.Min(s.Width, (int)Math.Min(right - scale, x + 2.2 * reach));
        int y0 = Math.Max(0, (int)Math.Ceiling(top)), y1 = Math.Min(s.Height, (int)bottom);
        if (x1 <= x0 || y1 <= y0) return;
        var side = new float[x1 - x0];
        for (int i = 0; i < side.Length; i++)
        {
            double d = (x0 + i + 0.5 - x) / reach;
            side[i] = (float)(strength * Math.Exp(-d * d));
        }
        for (int y = y0; y < y1; y++)
        {
            double t = (y + 0.5 - top) / (bottom - top);
            double v = 0.05 + 0.27 * t * t * t;
            uint* row = s.Bits + y * s.Width + x0;
            for (int i = 0; i < side.Length; i++)
            {
                uint p = row[i], a = p >> 24;
                // Only on the glass itself (not on its shadow or the rounded-off corners).
                if (a < 250) continue;
                uint w = (uint)(side[i] * v * 256);
                if (w != 0) row[i] = PixelImage.Over(PixelImage.Scale(0xFFFFFFFF, w), p);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double Distance(double qx, double qy, double radius)
    {
        if (qx <= 0) return qy - radius <= 0 && qy < 0 ? Math.Max(qx, qy) - radius : qy - radius;
        if (qy <= 0) return qx - radius;
        return Math.Sqrt(qx * qx + qy * qy) - radius;
    }

    /// <summary>A soft-edged rounded rectangle in one color.</summary>
    public static void Pill(LayeredSurface s, double left, double top, double right, double bottom, double radius, uint rgb, double opacity)
    {
        if (opacity <= 0) return;
        double cx = (left + right) / 2, cy = (top + bottom) / 2;
        radius = Math.Min(radius, Math.Min(right - left, bottom - top) / 2);
        double hw = (right - left) / 2 - radius, hh = (bottom - top) / 2 - radius;
        double r = (rgb >> 16) & 0xFF, g = (rgb >> 8) & 0xFF, b = rgb & 0xFF;
        int x0 = Math.Max(0, (int)left - 1), x1 = Math.Min(s.Width, (int)right + 2), y0 = Math.Max(0, (int)top - 1), y1 = Math.Min(s.Height, (int)bottom + 2);
        for (int y = y0; y < y1; y++)
        {
            uint* row = s.Bits + y * s.Width;
            for (int x = x0; x < x1; x++)
            {
                double a = Math.Clamp(0.5 - Distance(Math.Abs(x + 0.5 - cx) - hw, Math.Abs(y + 0.5 - cy) - hh, radius), 0, 1) * opacity;
                if (a > 0.003) row[x] = PixelImage.Over(Premultiplied(r, g, b, a), row[x]);
            }
        }
    }

    /// <summary>A small lamp: a bright pill with a halo in its color.</summary>
    public static void Lamp(LayeredSurface s, double cx, double cy, double width, double height, uint rgb, double brightness, double scale)
    {
        double halo = 7 * scale;
        double r = (rgb >> 16) & 0xFF, g = (rgb >> 8) & 0xFF, b = rgb & 0xFF;
        double radius = height / 2, hw = width / 2 - radius;
        int x0 = Math.Max(0, (int)(cx - width / 2 - halo)), x1 = Math.Min(s.Width, (int)(cx + width / 2 + halo) + 1);
        int y0 = Math.Max(0, (int)(cy - radius - halo)), y1 = Math.Min(s.Height, (int)(cy + radius + halo) + 1);
        for (int y = y0; y < y1; y++)
        {
            uint* row = s.Bits + y * s.Width;
            for (int x = x0; x < x1; x++)
            {
                double d = Distance(Math.Abs(x + 0.5 - cx) - hw, Math.Abs(y + 0.5 - cy), radius);
                double core = Math.Clamp(0.5 - d, 0, 1), f = Math.Clamp(1 - d / halo, 0, 1);
                double a = Math.Max(core * 0.95, 0.38 * f * f) * brightness;
                // Only on the glass: outside of it a halo would float in the air.
                if (a <= 0.003 || row[x] >> 24 < 200) continue;
                double white = core * 0.45;
                row[x] = PixelImage.Over(Premultiplied(r + (255 - r) * white, g + (255 - g) * white, b + (255 - b) * white, a), row[x]);
            }
        }
    }

    /// <summary>A thin vertical groove between two parts of a panel.</summary>
    public static void Groove(LayeredSurface s, double x, double top, double bottom, double scale)
    {
        int width = Math.Max(1, (int)Math.Round(scale)), left = (int)Math.Round(x);
        for (int y = Math.Max(0, (int)top); y < Math.Min(s.Height, bottom); y++)
        {
            double t = (y + 0.5 - top) / (bottom - top), a = Math.Sin(Math.Clamp(t, 0, 1) * Math.PI);
            for (int i = 0; i < width; i++)
            {
                int dark = left + i, bright = dark + width;
                if (dark >= 0 && dark < s.Width) s.Bits[y * s.Width + dark] = PixelImage.Over(Premultiplied(0, 0, 0, 0.35 * a), s.Bits[y * s.Width + dark]);
                if (bright >= 0 && bright < s.Width) s.Bits[y * s.Width + bright] = PixelImage.Over(Premultiplied(255, 255, 255, 0.28 * a), s.Bits[y * s.Width + bright]);
            }
        }
    }

    /// <summary>The Windows logo: four glossy panes, or plain ones in shades of <paramref name="plain"/>.</summary>
    public static PixelImage StartLogo(uint? plain = null)
    {
        const int size = 256;
        var px = new uint[size * size];
        const double inset = 22, gap = 12, radius = 10;
        double pane = (size - 2 * inset - gap) / 2;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                double best = -1;
                for (int i = 0; i < 4 && best <= 0; i++)
                {
                    double l = inset + (i % 2) * (pane + gap), t = inset + (i / 2) * (pane + gap);
                    double hw = pane / 2 - radius;
                    best = Math.Max(best, Math.Clamp(0.5 - Distance(Math.Abs(x + 0.5 - l - pane / 2) - hw, Math.Abs(y + 0.5 - t - pane / 2) - hw, radius), 0, 1));
                }
                if (best <= 0) continue;
                // Light blue at the top left to a deep blue at the bottom right, with a reflection on the upper half.
                double k = (x + y) / (2.0 * size);
                double r = 120 - 112 * k, g = 214 - 92 * k, b = 255 - 24 * k;
                double yy = y / (double)size, arc = 0.46 + 0.05 * (1 - Math.Pow(2.0 * x / size - 1, 2));
                double white = yy < arc ? 0.34 - 0.22 * yy / arc : 0;
                if (plain is uint c)
                {
                    // Lighter at the top left, darker at the bottom right.
                    double shade = 1.0 - 0.22 * k;
                    (r, g, b) = (((c >> 16) & 0xFF) * shade, ((c >> 8) & 0xFF) * shade, (c & 0xFF) * shade);
                    white = 0.16 * (1 - k);
                }
                px[y * size + x] = Premultiplied(r + (255 - r) * white, g + (255 - g) * white, b + (255 - b) * white, best);
            }
        }
        return PixelImage.FromPixels(size, px);
    }
}

/// <summary>Text as a coverage mask, so it can be put on a translucent surface (GDI text has no transparency).</summary>
internal sealed unsafe class TextMask
{
    private static readonly Dictionary<(string, IntPtr, int, int), TextMask> s_cache = new();
    private readonly byte[] _cover;

    public int Width { get; }
    public int Height { get; }

    private TextMask(int w, int h, byte[] cover) => (Width, Height, _cover) = (w, h, cover);

    /// <param name="maxWidth">Longer text ends in an ellipsis (0 = no limit). Line breaks are kept.</param>
    /// <param name="maxLines">More than one: text is wrapped to that many lines.</param>
    public static TextMask Get(string text, IntPtr font, int maxWidth = 0, int maxLines = 1)
    {
        var key = (text, font, maxWidth, maxLines);
        if (s_cache.TryGetValue(key, out var m)) return m;
        if (s_cache.Count > 400) s_cache.Clear();
        return s_cache[key] = Render(text, font, maxWidth, maxLines);
    }

    private static TextMask Render(string text, IntPtr font, int maxWidth, int maxLines)
    {
        if (text.Length == 0) return new TextMask(0, 0, Array.Empty<byte>());
        using var surface = new LayeredSurface();
        surface.Resize(1, 1);
        var calc = new RECT(0, 0, maxWidth > 0 ? maxWidth : 4000, 0);
        uint format = C.DT_NOPREFIX | C.DT_LEFT | (maxLines > 1 ? C.DT_WORDBREAK | C.DT_EDITCONTROL : 0);
        fixed (char* p = text)
        {
            var old = Gdi32.SelectObject(surface.Hdc, font);
            User32.DrawTextW(surface.Hdc, p, text.Length, &calc, format | C.DT_CALCRECT);
            int w = calc.Right - calc.Left + 2, h = calc.Bottom - calc.Top;
            if (maxLines > 1)
            {
                RECT line = default;
                User32.DrawTextW(surface.Hdc, p, 1, &line, C.DT_NOPREFIX | C.DT_CALCRECT);
                h = Math.Min(h, maxLines * (line.Bottom - line.Top));
            }
            Gdi32.SelectObject(surface.Hdc, old);
            if (maxWidth > 0) w = Math.Min(w, maxWidth);
            surface.Resize(w, h);
            surface.Clear();
            old = Gdi32.SelectObject(surface.Hdc, font);
            Gdi32.SetBkMode(surface.Hdc, C.TRANSPARENT);
            Gdi32.SetTextColor(surface.Hdc, 0xFFFFFF);
            var r = new RECT(1, 0, w, h);
            User32.DrawTextW(surface.Hdc, p, text.Length, &r, format | C.DT_END_ELLIPSIS);
            Gdi32.SelectObject(surface.Hdc, old);
            var cover = new byte[w * h];
            for (int i = 0; i < cover.Length; i++)
            {
                uint c = surface.Bits[i];
                cover[i] = (byte)((((c >> 16) & 0xFF) + 2 * ((c >> 8) & 0xFF) + (c & 0xFF)) / 4);
            }
            return new TextMask(w, h, cover);
        }
    }

    /// <param name="clipTop">Only the rows from here ...</param>
    /// <param name="clipBottom">... to here are drawn (lists that scroll).</param>
    public void Draw(LayeredSurface s, double left, double top, uint rgb, double opacity = 1, int clipTop = 0, int clipBottom = int.MaxValue)
    {
        int x0 = (int)Math.Round(left), y0 = (int)Math.Round(top);
        uint solid = 0xFF000000 | rgb;
        for (int y = Math.Max(0, clipTop - y0); y < Height && y0 + y < Math.Min(s.Height, clipBottom); y++)
        {
            uint* row = s.Bits + (y0 + y) * s.Width;
            for (int x = Math.Max(0, -x0); x < Width && x0 + x < s.Width; x++)
            {
                uint a = (uint)(_cover[y * Width + x] * opacity * 256 / 255);
                if (a != 0) row[x0 + x] = PixelImage.Over(PixelImage.Scale(solid, a), row[x0 + x]);
            }
        }
    }

    /// <summary>Text with a soft dark edge below it, readable on bright glass.</summary>
    public void DrawShadowed(LayeredSurface s, double left, double top, uint rgb, double scale)
    {
        Draw(s, left, top + Math.Max(1, scale), 0x000000, 0.55);
        Draw(s, left, top, rgb);
    }
}

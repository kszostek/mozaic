using System.Runtime.InteropServices;
using Mozaic.Core;
using Mozaic.Native;

namespace Mozaic.Platform;

/// <summary>
/// A small, blurred picture of the wallpaper behind the dock: the "frosted glass" is drawn from it. The dock's
/// strip belongs to the dock, so the wallpaper is what is behind it, and blurring it once costs nothing later
/// (unlike live blur, which the graphics card repeats for every frame).
/// </summary>
internal sealed class Backdrop(Rect area, int width, int height, uint[] pixels)
{
    public Rect Area { get; } = area;

    /// <summary>The blurred color at a screen position (0xRRGGBB, smoothly interpolated).</summary>
    public void Row(int screenY, int screenX, Span<uint> dst)
    {
        double sx = width / (double)Area.Width, sy = height / (double)Area.Height;
        double v = Math.Clamp((screenY + 0.5 - Area.Top) * sy - 0.5, 0, height - 1);
        int y0 = (int)v, y1 = Math.Min(y0 + 1, height - 1);
        uint ty = (uint)((v - y0) * 256);
        double u = (screenX + 0.5 - Area.Left) * sx - 0.5;
        for (int i = 0; i < dst.Length; i++, u += sx)
        {
            double c = Math.Clamp(u, 0, width - 1);
            int x0 = (int)c, x1 = Math.Min(x0 + 1, width - 1);
            uint tx = (uint)((c - x0) * 256);
            dst[i] = Mix(Mix(pixels[y0 * width + x0], pixels[y0 * width + x1], tx), Mix(pixels[y1 * width + x0], pixels[y1 * width + x1], tx), ty);
        }
    }

    private static uint Mix(uint a, uint b, uint t)
    {
        uint u = 256 - t;
        return ((((a & 0xFF00FF) * u + (b & 0xFF00FF) * t) >> 8) & 0xFF00FF) | ((((a >> 8) & 0xFF) * u + ((b >> 8) & 0xFF) * t) & 0xFF00);
    }
}

internal static unsafe class Wallpaper
{
    private const uint SPI_GETDESKWALLPAPER = 0x73;

    /// <summary>The file shown on a monitor and how it is fitted (DESKTOP_WALLPAPER_POSITION).</summary>
    public sealed record Source(string Path, int Position, uint Background, DateTime Changed);

    private const int Center = 0, Tile = 1, Stretch = 2, Fit = 3, Fill = 4, Span = 5;

    public static Source? Find(Rect monitor)
    {
        string? path = null;
        int position = Fill;
        uint background = 0;
        // IDesktopWallpaper knows the picture of each monitor (slideshows, one picture per monitor).
        var dw = Com.Create("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD", "B92B56A9-8B55-4E14-9A89-0199BBB6F93B");
        if (dw != 0)
        {
            ((delegate* unmanaged<IntPtr, int*, int>)Com.Method(dw, 11))(dw, &position);
            ((delegate* unmanaged<IntPtr, uint*, int>)Com.Method(dw, 9))(dw, &background);
            uint count = 0;
            ((delegate* unmanaged<IntPtr, uint*, int>)Com.Method(dw, 6))(dw, &count);
            for (uint i = 0; i < count && path == null; i++)
            {
                IntPtr id = 0;
                if (((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)Com.Method(dw, 5))(dw, i, &id) < 0 || id == 0) continue;
                RECT r;
                if (((delegate* unmanaged<IntPtr, IntPtr, RECT*, int>)Com.Method(dw, 7))(dw, id, &r) >= 0 &&
                    r.ToRect().Contains(monitor.CenterX, monitor.CenterY))
                {
                    IntPtr file = 0;
                    if (((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int>)Com.Method(dw, 4))(dw, id, &file) >= 0) path = Com.TakeString(file);
                }
                Marshal.FreeCoTaskMem(id);
            }
            Com.Release(ref dw);
        }
        if (string.IsNullOrEmpty(path))
        {
            var buf = stackalloc char[520];
            if (User32.SystemParametersInfoW(SPI_GETDESKWALLPAPER, 520, buf, 0)) path = new string(buf);
        }
        // COLORREF → 0xRRGGBB
        background = ((background & 0xFF) << 16) | (background & 0xFF00) | ((background >> 16) & 0xFF);
        return new Source(path ?? "", position, background, File.Exists(path) ? File.GetLastWriteTimeUtc(path) : default);
    }

    /// <summary>
    /// Renders the part of the wallpaper behind <paramref name="area"/>, scaled down by <paramref name="scale"/>;
    /// with <paramref name="blur"/> it is smoothed into frosted glass.
    /// </summary>
    public static Backdrop Render(Source source, Rect monitor, Rect virtualScreen, Rect area, int scale, bool blur)
    {
        int w = Math.Max(1, area.Width / scale), h = Math.Max(1, area.Height / scale);
        var px = new uint[w * h];
        Array.Fill(px, 0xFF000000 | source.Background);
        var input = new GdiPlus.StartupInput { Version = 1 };
        if (GdiPlus.GdiplusStartup(out var token, &input, 0) == 0)
        {
            try
            {
                if (!Draw(source.Path) && !Draw(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                        @"Microsoft\Windows\Themes\TranscodedWallpaper")))
                    Log.Debug("no readable wallpaper: plain glass");
            }
            finally
            {
                GdiPlus.GdiplusShutdown(token);
            }
        }
        if (blur)
        {
            int radius = Math.Max(1, 22 / scale);
            for (int i = 0; i < 3; i++) BoxBlur(px, w, h, radius);
            // Blurring washes colors out; glass looks better with a little more of them.
            for (int i = 0; i < px.Length; i++) px[i] = Saturate(px[i], 1.45);
        }
        return new Backdrop(area, w, h, px);

        bool Draw(string file)
        {
            if (file.Length == 0 || !File.Exists(file) || GdiPlus.GdipCreateBitmapFromFile(file, out var image) != 0) return false;
            IntPtr target = 0, g = 0;
            try
            {
                if (GdiPlus.GdipGetImageWidth(image, out uint iw) != 0 || GdiPlus.GdipGetImageHeight(image, out uint ih) != 0 || iw == 0 || ih == 0) return false;
                var on = source.Position == Span ? virtualScreen : monitor;
                double sx = on.Width / (double)iw, sy = on.Height / (double)ih;
                (sx, sy) = source.Position switch
                {
                    Stretch => (sx, sy),
                    Fit => (Math.Min(sx, sy), Math.Min(sx, sy)),
                    Center or Tile => (1.0, 1.0),
                    _ => (Math.Max(sx, sy), Math.Max(sx, sy)),
                };
                double left = on.Left + (on.Width - iw * sx) / 2, top = on.Top + (on.Height - ih * sy) / 2;
                fixed (uint* p = px)
                {
                    if (GdiPlus.GdipCreateBitmapFromScan0(w, h, w * 4, GdiPlus.Format32bppPArgb, p, out target) != 0) return false;
                    if (GdiPlus.GdipGetImageGraphicsContext(target, out g) != 0) return false;
                    GdiPlus.GdipSetInterpolationMode(g, GdiPlus.InterpolationHighQualityBilinear);
                    double k = 1.0 / scale;
                    int r = GdiPlus.GdipDrawImageRectRect(g, image, (float)((left - area.Left) * k), (float)((top - area.Top) * k),
                        (float)(iw * sx * k), (float)(ih * sy * k), 0, 0, iw, ih, GdiPlus.UnitPixel, 0, 0, 0);
                    GdiPlus.GdipDeleteGraphics(g);
                    g = 0;
                    GdiPlus.GdipDisposeImage(target);
                    target = 0;
                    return r == 0;
                }
            }
            finally
            {
                if (g != 0) GdiPlus.GdipDeleteGraphics(g);
                if (target != 0) GdiPlus.GdipDisposeImage(target);
                GdiPlus.GdipDisposeImage(image);
            }
        }
    }

    private static uint Saturate(uint c, double amount)
    {
        double r = (c >> 16) & 0xFF, g = (c >> 8) & 0xFF, b = c & 0xFF, gray = 0.3 * r + 0.59 * g + 0.11 * b;
        uint Ch(double v) => (uint)Math.Clamp(gray + (v - gray) * amount, 0, 255);
        return 0xFF000000 | Ch(r) << 16 | Ch(g) << 8 | Ch(b);
    }

    private static void BoxBlur(uint[] px, int w, int h, int radius)
    {
        var line = new uint[Math.Max(w, h)];
        for (int y = 0; y < h; y++) BlurLine(px, y * w, 1, w, radius, line);
        for (int x = 0; x < w; x++) BlurLine(px, x, w, h, radius, line);
    }

    private static void BlurLine(uint[] px, int start, int stride, int n, int radius, uint[] line)
    {
        for (int i = 0; i < n; i++) line[i] = px[start + i * stride];
        int count = 2 * radius + 1, r = 0, g = 0, b = 0;
        for (int i = -radius; i <= radius; i++)
        {
            uint c = line[Math.Clamp(i, 0, n - 1)];
            r += (int)((c >> 16) & 0xFF);
            g += (int)((c >> 8) & 0xFF);
            b += (int)(c & 0xFF);
        }
        for (int i = 0; i < n; i++)
        {
            px[start + i * stride] = 0xFF000000 | (uint)(r / count) << 16 | (uint)(g / count) << 8 | (uint)(b / count);
            uint add = line[Math.Min(i + radius + 1, n - 1)], del = line[Math.Max(i - radius, 0)];
            r += (int)((add >> 16) & 0xFF) - (int)((del >> 16) & 0xFF);
            g += (int)((add >> 8) & 0xFF) - (int)((del >> 8) & 0xFF);
            b += (int)(add & 0xFF) - (int)(del & 0xFF);
        }
    }
}

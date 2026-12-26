using Mozaic.Native;

namespace Mozaic.Platform;

/// <summary>
/// A square picture (an icon) as premultiplied 0xAARRGGBB pixels with halved copies of itself, so that it can be
/// drawn smoothly at any size and at fractional positions — what the magnifying dock needs on every frame.
/// </summary>
internal sealed unsafe class PixelImage
{
    private readonly (int Size, uint[] Px)[] _mips;

    private PixelImage(int size, uint[] px)
    {
        var mips = new List<(int, uint[])> { (size, px) };
        while (size >= 32 && size % 2 == 0)
        {
            px = Halve(px, size);
            size /= 2;
            mips.Add((size, px));
        }
        _mips = mips.ToArray();
    }

    public int Size => _mips[0].Size;

    public static PixelImage FromPixels(int size, uint[] premultiplied) => new(size, premultiplied);

    private static uint[] Halve(uint[] src, int size)
    {
        int n = size / 2;
        var dst = new uint[n * n];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                int i = 2 * y * size + 2 * x;
                uint a = src[i], b = src[i + 1], c = src[i + size], d = src[i + size + 1];
                uint rb = ((a & 0xFF00FF) + (b & 0xFF00FF) + (c & 0xFF00FF) + (d & 0xFF00FF) + 0x020002) >> 2;
                uint ag = (((a >> 8) & 0xFF00FF) + ((b >> 8) & 0xFF00FF) + ((c >> 8) & 0xFF00FF) + ((d >> 8) & 0xFF00FF) + 0x020002) >> 2;
                dst[y * n + x] = (rb & 0xFF00FF) | ((ag & 0xFF00FF) << 8);
            }
        }
        return dst;
    }

    /// <summary>From a 32-bit bitmap of the shell (takes the pixels, the caller keeps the handle).</summary>
    public static PixelImage? FromBitmap(IntPtr bitmap)
    {
        BITMAP bm;
        if (Gdi32.GetObjectW(bitmap, sizeof(BITMAP), &bm) == 0 || bm.bmWidth <= 0 || bm.bmHeight == 0) return null;
        int w = bm.bmWidth, h = Math.Abs(bm.bmHeight);
        var px = new uint[w * h];
        var bi = Header(w, h);
        var dc = User32.GetDC(0);
        int lines;
        fixed (uint* p = px) lines = Gdi32.GetDIBits(dc, bitmap, 0, (uint)h, p, &bi, C.DIB_RGB_COLORS);
        User32.ReleaseDC(0, dc);
        if (lines == 0) return null;
        bool anyAlpha = false, straight = false;
        foreach (uint c in px)
        {
            uint a = c >> 24;
            if (a != 0) anyAlpha = true;
            if (((c >> 16) & 0xFF) > a || ((c >> 8) & 0xFF) > a || (c & 0xFF) > a) straight = true;
        }
        for (int i = 0; i < px.Length; i++)
        {
            uint c = px[i], a = c >> 24;
            if (!anyAlpha) px[i] = 0xFF000000 | c;
            else if (straight) px[i] = (a << 24) | (((c >> 16) & 0xFF) * a / 255 << 16) | (((c >> 8) & 0xFF) * a / 255 << 8) | ((c & 0xFF) * a / 255);
        }
        return Squared(px, w, h);
    }

    /// <summary>
    /// From an icon of any process and any kind. It is drawn once on black and once on white: the difference
    /// gives the transparency, also for old icons that only have a mask.
    /// </summary>
    public static PixelImage? FromIcon(IntPtr icon)
    {
        if (icon == 0) return null;
        int size = IconSize(icon);
        if (size <= 0) return null;
        using var black = new LayeredSurface();
        using var white = new LayeredSurface();
        black.Resize(size, size);
        white.Resize(size, size);
        black.Clear();
        new Span<uint>(white.Bits, size * size).Fill(0x00FFFFFF);
        const uint normal = 3;
        if (!User32.DrawIconEx(black.Hdc, 0, 0, icon, size, size, 0, 0, normal) ||
            !User32.DrawIconEx(white.Hdc, 0, 0, icon, size, size, 0, 0, normal)) return null;
        var px = new uint[size * size];
        for (int i = 0; i < px.Length; i++)
        {
            uint b = black.Bits[i] & 0xFFFFFF, w = white.Bits[i] & 0xFFFFFF;
            int a = 255 - Math.Clamp((int)((w >> 8) & 0xFF) - (int)((b >> 8) & 0xFF), 0, 255);
            px[i] = a == 0 ? 0 : ((uint)a << 24) | b;
        }
        return Squared(px, size, size);
    }

    private static int IconSize(IntPtr icon)
    {
        ICONINFO info;
        if (!User32.GetIconInfo(icon, &info)) return 0;
        BITMAP bm;
        int size = 0;
        if (info.hbmColor != 0 && Gdi32.GetObjectW(info.hbmColor, sizeof(BITMAP), &bm) != 0) size = bm.bmWidth;
        else if (info.hbmMask != 0 && Gdi32.GetObjectW(info.hbmMask, sizeof(BITMAP), &bm) != 0) size = bm.bmWidth;
        if (info.hbmColor != 0) Gdi32.DeleteObject(info.hbmColor);
        if (info.hbmMask != 0) Gdi32.DeleteObject(info.hbmMask);
        return Math.Min(size, 256);
    }

    private static BITMAPINFOHEADER Header(int w, int h) => new()
    {
        biSize = (uint)sizeof(BITMAPINFOHEADER),
        biWidth = w,
        biHeight = -h,
        biPlanes = 1,
        biBitCount = 32,
        biCompression = C.BI_RGB,
    };

    /// <summary>
    /// Makes the picture square. A program without a large icon comes back as a small one lost in a large picture
    /// (with a thin frame around it): then only the part that has something in it is used.
    /// </summary>
    private static PixelImage? Squared(uint[] px, int w, int h)
    {
        int frame = Math.Min(w, h) >= 96 ? 8 : 0;
        int l = w, t = h, r = -1, b = -1;
        for (int y = frame; y < h - frame; y++)
        {
            for (int x = frame; x < w - frame; x++)
            {
                if (px[y * w + x] >> 24 < 8) continue;
                if (x < l) l = x;
                if (x > r) r = x;
                if (y < t) t = y;
                if (y > b) b = y;
            }
        }
        if (r < 0) return null;
        int content = Math.Max(r - l + 1, b - t + 1);
        int x0 = 0, y0 = 0, side = Math.Max(w, h);
        if (side >= 96 && content * 2 <= side)
        {
            side = content + content / 8;
            side += side % 2;
            x0 = l - (side - (r - l + 1)) / 2;
            y0 = t - (side - (b - t + 1)) / 2;
        }
        else if (w == h)
        {
            return new PixelImage(w, px);
        }
        else
        {
            x0 = -(side - w) / 2;
            y0 = -(side - h) / 2;
        }
        var sq = new uint[side * side];
        for (int y = 0; y < side; y++)
        {
            int sy = y + y0;
            if (sy < 0 || sy >= h) continue;
            for (int x = 0; x < side; x++)
            {
                int sx = x + x0;
                if (sx >= 0 && sx < w) sq[y * side + x] = px[sy * w + sx];
            }
        }
        return new PixelImage(side, sq);
    }

    /// <summary>
    /// Draws the picture over <paramref name="dst"/> with its top-left corner at (x, y) and the given size.
    /// <paramref name="flip"/> mirrors it top to bottom and fades it out downwards within
    /// <paramref name="fadeHeight"/> pixels (a reflection). Rows outside clipTop..clipBottom stay untouched.
    /// </summary>
    public void Draw(LayeredSurface dst, double x, double y, double size, double opacity = 1, bool flip = false,
        double fadeHeight = 0, int clipTop = 0, int clipBottom = int.MaxValue)
    {
        if (size < 1 || opacity <= 0) return;
        var (n, px) = _mips[0];
        for (int i = _mips.Length - 1; i >= 0; i--)
        {
            if (_mips[i].Size < size * 0.98) continue;
            (n, px) = _mips[i];
            break;
        }
        double step = n / size;
        int x0 = Math.Max(0, (int)Math.Floor(x)), x1 = Math.Min(dst.Width, (int)Math.Ceiling(x + size));
        int y0 = Math.Max(Math.Max(0, clipTop), (int)Math.Floor(y)), y1 = Math.Min(Math.Min(dst.Height, clipBottom), (int)Math.Ceiling(y + size));
        if (fadeHeight > 0) y1 = Math.Min(y1, (int)Math.Ceiling(y + fadeHeight));
        // 16.16 fixed point; sample positions are pixel centers.
        int stepFx = (int)(step * 65536);
        int startX = (int)(((x0 + 0.5 - x) * step - 0.5) * 65536);
        fixed (uint* src = px)
        {
            for (int py = y0; py < y1; py++)
            {
                double v = (py + 0.5 - y) * step - 0.5;
                if (flip) v = n - 1 - v;
                int iy = (int)Math.Floor(v);
                uint fy = (uint)((v - iy) * 256);
                if (iy < -1 || iy >= n) continue;
                double rowOpacity = opacity;
                if (fadeHeight > 0) rowOpacity *= Math.Clamp(1 - (py + 0.5 - y) / fadeHeight, 0, 1);
                uint alpha = (uint)(rowOpacity * 256);
                if (alpha == 0) continue;
                uint* row0 = iy >= 0 ? src + iy * n : null;
                uint* row1 = iy + 1 < n ? src + (iy + 1) * n : null;
                uint* d = dst.Bits + py * dst.Width + x0;
                int fx = startX;
                for (int px1 = x0; px1 < x1; px1++, d++, fx += stepFx)
                {
                    int ix = fx >> 16;
                    if (ix < -1 || ix >= n) continue;
                    uint wx = (uint)(fx >> 8) & 0xFF;
                    uint a = 0, b = 0, c = 0, e = 0;
                    if (row0 != null)
                    {
                        if (ix >= 0) a = row0[ix];
                        if (ix + 1 < n) b = row0[ix + 1];
                    }
                    if (row1 != null)
                    {
                        if (ix >= 0) c = row1[ix];
                        if (ix + 1 < n) e = row1[ix + 1];
                    }
                    if ((a | b | c | e) == 0) continue;
                    uint s = Lerp(Lerp(a, b, wx), Lerp(c, e, wx), fy);
                    if (alpha < 256) s = Scale(s, alpha);
                    *d = Over(s, *d);
                }
            }
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static uint Lerp(uint a, uint b, uint t)
    {
        uint u = 256 - t;
        uint rb = (((a & 0xFF00FF) * u + (b & 0xFF00FF) * t) >> 8) & 0xFF00FF;
        uint ag = (((a >> 8) & 0xFF00FF) * u + ((b >> 8) & 0xFF00FF) * t) & 0xFF00FF00;
        return rb | ag;
    }

    /// <summary>All four channels times t/256.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static uint Scale(uint c, uint t) =>
        ((((c & 0xFF00FF) * t) >> 8) & 0xFF00FF) | ((((c >> 8) & 0xFF00FF) * t) & 0xFF00FF00);

    /// <summary>Premultiplied <paramref name="s"/> over <paramref name="d"/>.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static uint Over(uint s, uint d)
    {
        uint a = s >> 24;
        if (a == 255) return s;
        return s + Scale(d, 256 - a - (a >> 7));
    }
}

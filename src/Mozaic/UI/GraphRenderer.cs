using Mozaic.Status;

namespace Mozaic.UI;

/// <summary>
/// Draws the performance graphs pixel by pixel (smooth, anti-aliased) over whatever the target already contains:
/// the plain background of the bar's panels or the glass of the dock. Pixels are opaque 0xRRGGBB; the unused top
/// byte is not kept.
/// </summary>
internal sealed unsafe class GraphRenderer
{
    private readonly float[] _main = new float[1024], _second = new float[1024];

    /// <summary>The graph is drawn on something bright: its lines stand out by being darker, not lighter.</summary>
    public bool OnLight { get; set; }

    private uint Contrast => OnLight ? 0x0B1220u : 0xFFFFFFu;

    /// <param name="px">First pixel of the graph.</param>
    /// <param name="stride">Pixels from one row to the next.</param>
    /// <param name="colorOf">Color of a series ("cpu", "down", "up", …).</param>
    public void Render(GraphData data, uint* px, int stride, int w, int h, Func<string, uint> colorOf, double scale)
    {
        if (data.Kind == "audio") RenderAudio(data, px, stride, w, h, colorOf("audio"));
        else RenderArea(data, px, stride, w, h, colorOf(data.Kind == "net" ? "down" : data.Kind), colorOf("up"), scale);
    }

    /// <summary>Mixes <paramref name="src"/> over a 0xRRGGBB pixel with opacity <paramref name="a"/>.</summary>
    public static uint Mix(uint dst, uint src, double a)
    {
        if (a <= 0) return dst;
        if (a >= 1) return src;
        uint Ch(int sh) => (uint)(((dst >> sh) & 0xFF) * (1 - a) + ((src >> sh) & 0xFF) * a + 0.5);
        return (Ch(16) << 16) | (Ch(8) << 8) | Ch(0);
    }

    /// <summary>A history value at a fractional sample index (linear interpolation: smooth curves, no steps).</summary>
    private static double At(float[] a, int count, double index)
    {
        if (index <= 0) return a[0];
        if (index >= count - 1) return a[count - 1];
        int i = (int)index;
        double f = index - i;
        return a[i] * (1 - f) + a[i + 1] * f;
    }

    /// <summary>Area chart: gradient fill under a smooth line, the oldest part fading out on the left.</summary>
    private void RenderArea(GraphData data, uint* px, int stride, int w, int h, uint color, uint upColor, double s)
    {
        int n = data.Main.CopyTo(_main);
        int n2 = data.Second?.CopyTo(_second) ?? 0;
        if (n < 2) return;
        double max = data.ScaleMax;
        if (max <= 0)
        {
            max = data.ScaleFloor;
            for (int i = 0; i < n; i++) max = Math.Max(max, _main[i]);
            for (int i = 0; i < n2; i++) max = Math.Max(max, _second[i]);
            max *= 1.15;
        }
        double min = data.Kind == "cputemp" ? 20 : 0;
        int cap = data.Main.Capacity;
        double step = (w - 1) / (double)Math.Max(1, cap - 1);
        double top = 2, bottom = h - 1.5;
        double Y(double v) => bottom - Math.Clamp((v - min) / (max - min), 0, 1) * (bottom - top);
        double Index(double x, int count) => count - 1 - (w - 1 - x) / step;
        double halfLine = Math.Max(0.7, 0.8 * s);
        uint lineColor = Mix(color, Contrast, OnLight ? 0.12 : 0.25);
        double oldest = w - 1 - (n - 1) * step, fadeW = Math.Max(8, w * 0.18);
        for (int x = 0; x < w; x++)
        {
            if (x + 0.5 < oldest) continue;
            double fade = Math.Clamp((x + 0.5 - oldest) / fadeW, 0.15, 1);
            double yc = Y(At(_main, n, Index(x + 0.5, n)));
            double ya = Y(At(_main, n, Index(x, n))), yb = Y(At(_main, n, Index(x + 1, n)));
            double lo = Math.Min(ya, yb) - halfLine, hi = Math.Max(ya, yb) + halfLine;
            double lo2 = 0, hi2 = -1;
            if (n2 >= 2)
            {
                double ua = Y(At(_second, n2, Index(x, n2))), ub = Y(At(_second, n2, Index(x + 1, n2)));
                lo2 = Math.Min(ua, ub) - halfLine;
                hi2 = Math.Max(ua, ub) + halfLine;
            }
            for (int y = 0; y < h; y++)
            {
                uint* p = px + y * stride + x;
                uint v = *p;
                double below = Math.Clamp(y + 1 - yc, 0, 1);
                if (below > 0)
                {
                    double depth = Math.Clamp((y + 0.5 - yc) / Math.Max(1, bottom - yc), 0, 1);
                    v = Mix(v, color, (0.55 - 0.45 * depth) * below * fade);
                }
                double line = Math.Min(y + 1, hi) - Math.Max(y, lo);
                if (line > 0) v = Mix(v, lineColor, Math.Min(1, line) * fade);
                double line2 = Math.Min(y + 1, hi2) - Math.Max(y, lo2);
                if (line2 > 0) v = Mix(v, upColor, Math.Min(1, line2) * fade);
                *p = v;
            }
        }
    }

    /// <summary>
    /// Sound as a stereo waveform envelope: the left channel above the middle line, the right one below,
    /// smooth edges, bright in the middle and fading towards the edges and towards older sound.
    /// </summary>
    private void RenderAudio(GraphData data, uint* px, int stride, int w, int h, uint color)
    {
        int n = data.Main.CopyTo(_main);
        int n2 = data.Second?.CopyTo(_second) ?? 0;
        double mid = h / 2.0, half = mid - 2;
        // Faint middle line.
        int my = (int)mid;
        for (int x = 0; x < w; x++) px[my * stride + x] = Mix(px[my * stride + x], color, 0.25);
        if (n < 2) return;
        int cap = data.Main.Capacity;
        double step = (w - 1) / (double)Math.Max(1, cap - 1);
        double oldest = w - 1 - (n - 1) * step, fadeW = Math.Max(8, w * 0.25);
        // Scaled to the loudest sound shown (like an audio editor's waveform), so quiet and loud passages differ.
        double loudest = 0.05;
        for (int i = 0; i < n; i++) loudest = Math.Max(loudest, _main[i]);
        for (int i = 0; i < n2; i++) loudest = Math.Max(loudest, _second[i]);
        double scale = half * 0.95 / loudest;
        for (int x = 0; x < w; x++)
        {
            if (x + 0.5 < oldest) continue;
            double index = n - 1 - (w - 1 - (x + 0.5)) / step;
            double left = At(_main, n, index), right = n2 >= 2 ? At(_second, n2, index) : left;
            double ht = left * scale, hb = right * scale;
            if (ht < 0.05 && hb < 0.05) continue;
            double fade = Math.Clamp((x + 0.5 - oldest) / fadeW, 0.1, 1);
            for (int y = 0; y < h; y++)
            {
                double yy = y + 0.5;
                double d = yy < mid ? mid - yy : yy - mid;
                double env = yy < mid ? ht : hb;
                double cover = Math.Clamp(env - d + 0.5, 0, 1);
                if (cover <= 0) continue;
                double t = Math.Clamp(d / half, 0, 1);
                double edge = Math.Clamp(1 - Math.Abs(env - d), 0, 1);
                uint c = Mix(color, Contrast, (0.2 * (1 - t) + 0.45 * edge) * (OnLight ? 0.5 : 1));
                uint* p = px + y * stride + x;
                *p = Mix(*p, c, cover * (0.5 + 0.45 * edge - 0.2 * t) * fade);
            }
        }
    }
}

using Mozaic.Core;
using Mozaic.Core.Config;
using Mozaic.Native;
using Mozaic.Platform;
using Mozaic.Status;

namespace Mozaic.UI;

/// <summary>
/// One performance graph on the bar: a child window of the bar, so that a new sample repaints only this
/// small window (the audio graph repaints up to 30 times a second while something plays, the others once
/// per sample). Area chart with a line, newest sample on the right; the audio graph is a mirrored level
/// history that looks like a waveform. Clicking it opens Task Manager.
/// </summary>
internal sealed unsafe class GraphPanel : Win32Window
{
    private readonly WindowManager _wm;
    private readonly Node _output;
    private readonly float[] _main = new float[1024], _second = new float[1024];
    private readonly LayeredSurface _pixels = new();
    private Rect _rect;
    private bool _shown;

    public GraphPanel(WindowManager wm, Node output, IntPtr bar, string kind)
    {
        _wm = wm;
        _output = output;
        Kind = kind;
        Create(0, C.WS_CHILD, "Mozaic graph " + kind, new Rect(0, 0, 1, 1), bar);
    }

    public string Kind { get; }

    /// <summary>Position inside the bar (client coordinates).</summary>
    public void Place(Rect r)
    {
        if (_shown && r == _rect) return;
        _rect = r;
        _shown = true;
        User32.SetWindowPos(Handle, 0, r.Left, r.Top, r.Width, r.Height, C.SWP_NOZORDER | C.SWP_NOACTIVATE | C.SWP_SHOWWINDOW);
        Invalidate();
    }

    public void HidePanel()
    {
        if (!_shown) return;
        _shown = false;
        User32.ShowWindow(Handle, C.SW_HIDE);
    }

    public void Refresh()
    {
        if (_shown) Invalidate();
    }

    private static uint Blend(uint a, uint b, double t)
    {
        uint Ch(int s) => (uint)Math.Round(((a >> s) & 0xFF) * (1 - t) + ((b >> s) & 0xFF) * t);
        return (Ch(16) << 16) | (Ch(8) << 8) | Ch(0);
    }

    private BarColors Colors => _wm.Config.Bar?.Colors ?? new BarColors();

    private uint ColorOf(string series) => Colors.GraphColors.TryGetValue(series, out var c) ? c : 0x3B82F6;

    protected override void OnPaint(Canvas c)
    {
        var colors = Colors;
        uint bg = colors.GraphBackground;
        int w = c.Width, h = c.Height;
        var full = new Rect(0, 0, w, h);
        var data = _wm.Perf.Get(Kind);
        double s = _output.Dpi / 96.0;
        uint main = ColorOf(Kind == "net" ? "down" : Kind);

        // The graph is drawn pixel by pixel (smooth, anti-aliased) into a small buffer, then copied.
        _pixels.Resize(w, h);
        new Span<uint>(_pixels.Bits, w * h).Fill(bg);
        if (data != null)
        {
            if (Kind == "audio") RenderAudio(data, w, h, main);
            else RenderArea(data, w, h, main, s);
        }
        Gdi32.BitBlt(c.Hdc, 0, 0, w, h, _pixels.Hdc, 0, 0, C.SRCCOPY);
        if (data == null) return;

        // Label and value in the top-left corner, with a shadow so they stay readable over the graph.
        var font = _wm.Config.Bar?.Font ?? _wm.Config.Font;
        c.SetFont(Fonts.Get(font.Family, Math.Max(7, font.Size - 1), _output.Dpi, C.FW_SEMIBOLD));
        int pad = Math.Max(2, (int)Math.Round(4 * s));
        int lineH = Fonts.LineHeight(Math.Max(7, font.Size - 1), _output.Dpi);
        var textRect = new Rect(pad, 0, w - pad, Math.Min(h, lineH + pad / 2));
        int labelW = c.MeasureWidth(data.Label);
        void Shadowed(string text, Rect r, uint color)
        {
            if (text.Length == 0) return;
            c.Text(text, new Rect(r.Left + 1, r.Top + 1, r.Right + 1, r.Bottom + 1), bg, C.DT_LEFT);
            c.Text(text, r, color, C.DT_LEFT);
        }
        Shadowed(data.Label, textRect, Blend(colors.GraphText, main, 0.45));
        Shadowed(data.Value, new Rect(textRect.Left + labelW + pad, textRect.Top, textRect.Right, textRect.Bottom), colors.GraphText);
        c.Frame(full, Blend(bg, main, 0.3), 1);
    }

    /// <summary>Mixes <paramref name="src"/> over a 0xRRGGBB pixel with opacity <paramref name="a"/>.</summary>
    private static uint Mix(uint dst, uint src, double a)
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
    private void RenderArea(GraphData data, int w, int h, uint color, double s)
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
        uint lineColor = Mix(color, 0xFFFFFF, 0.25), upColor = ColorOf("up");
        double oldest = w - 1 - (n - 1) * step, fadeW = Math.Max(8, w * 0.18);
        uint* px = _pixels.Bits;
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
                uint* p = px + y * w + x;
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
    private void RenderAudio(GraphData data, int w, int h, uint color)
    {
        int n = data.Main.CopyTo(_main);
        int n2 = data.Second?.CopyTo(_second) ?? 0;
        uint* px = _pixels.Bits;
        double mid = h / 2.0, half = mid - 2;
        // Faint middle line.
        uint axis = Mix(px[0], color, 0.25);
        int my = (int)mid;
        for (int x = 0; x < w; x++) px[my * w + x] = axis;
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
                uint c = Mix(color, 0xFFFFFF, 0.2 * (1 - t) + 0.45 * edge);
                uint* p = px + y * w + x;
                *p = Mix(*p, c, cover * (0.5 + 0.45 * edge - 0.2 * t) * fade);
            }
        }
    }

    protected override void OnDestroyed() => _pixels.Dispose();

    protected override bool WndProc(uint msg, IntPtr wParam, IntPtr lParam, out IntPtr result)
    {
        if (NoActivate(msg, out result)) return true;
        if (msg == C.WM_LBUTTONUP)
        {
            _wm.RunCommand("exec taskmgr.exe", fromUser: false);
            return true;
        }
        return false;
    }
}

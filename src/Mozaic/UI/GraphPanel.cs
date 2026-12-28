using Mozaic.Core;
using Mozaic.Core.Config;
using Mozaic.Core.Neumorphism;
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
    private readonly GraphRenderer _renderer = new();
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
        var skin = _wm.Skin;
        uint bg = skin?.Palette.Floor ?? colors.GraphBackground;
        int w = c.Width, h = c.Height;
        var full = new Rect(0, 0, w, h);
        var data = _wm.Perf.Get(Kind);
        double s = _output.Dpi / 96.0;
        uint main = ColorOf(Kind == "net" ? "down" : Kind);

        // Drawn into a small buffer, then copied.
        _pixels.Resize(w, h);
        new Span<uint>(_pixels.Bits, w * h).Fill(bg);
        _renderer.OnLight = skin is { Palette.IsDark: false };
        if (data != null) _renderer.Render(data, _pixels.Bits, w, w, h, ColorOf, s);
        if (skin != null)
        {
            foreach (ref uint px in new Span<uint>(_pixels.Bits, w * h)) px |= 0xFF000000;
            Neu.Sink(_pixels, full, 7 * s, Math.Min(skin.Depth, 5) * 0.6 * s, skin);
        }
        Gdi32.BitBlt(c.Hdc, 0, 0, w, h, _pixels.Hdc, 0, 0, C.SRCCOPY);
        if (data == null) return;

        // Label and value in the top-left corner, with a shadow so they stay readable over the graph.
        var font = _wm.Config.Bar?.Font ?? _wm.Config.Font;
        c.SetFont(Fonts.Get(font.Family, Math.Max(7, font.Size - 1), _output.Dpi, C.FW_SEMIBOLD));
        int pad = Math.Max(2, (int)Math.Round((skin != null ? 8 : 4) * s));
        int lineH = Fonts.LineHeight(Math.Max(7, font.Size - 1), _output.Dpi);
        var textRect = new Rect(pad, 0, w - pad, Math.Min(h, lineH + pad / 2));
        int labelW = c.MeasureWidth(data.Label);
        if (skin != null)
        {
            c.Text(data.Label, textRect, NeuPalette.Readable(main, bg, 3.5), C.DT_LEFT);
            c.Text(data.Value, new Rect(textRect.Left + labelW + pad, textRect.Top, textRect.Right, textRect.Bottom), skin.Palette.Text, C.DT_LEFT);
            return;
        }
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

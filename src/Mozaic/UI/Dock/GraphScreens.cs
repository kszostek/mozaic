using Mozaic.Core;
using Mozaic.Core.Config;
using Mozaic.Core.Neumorphism;
using Mozaic.Native;
using Mozaic.Platform;
using Mozaic.Status;

namespace Mozaic.UI;

/// <summary>Draws performance graphs on small screens set into a panel (of the dock or the side column).</summary>
internal sealed unsafe class GraphScreens(GlassView view)
{
    private readonly GraphRenderer _renderer = new();

    private static readonly BarColors s_defaults = new();

    private uint ColorOf(string series) =>
        (view.Config.Bar?.Colors ?? s_defaults).GraphColors.TryGetValue(series, out var c) ? c : 0x3B82F6;

    /// <summary>A recess in the glass: dark, with a shadow along its upper edge and light on the lower one.</summary>
    public void Engrave(LayeredSurface surface, Rect r, double radius)
    {
        for (int y = r.Top - 1; y <= r.Bottom; y++)
        {
            for (int x = r.Left - 1; x <= r.Right; x++)
            {
                if (x < 0 || y < 0 || x >= surface.Width || y >= surface.Height) continue;
                double d = ShapeMath.RoundRectDistance(x + 0.5, y + 0.5, r, radius);
                double cover = ShapeMath.Coverage(d);
                ref uint p = ref surface.Bits[y * surface.Width + x];
                double lower = (y + 0.5 - r.Top) / r.Height;
                // The bright lower lip lies just outside of the recess.
                double lip = Math.Clamp(1 - Math.Abs(d - 0.8), 0, 1) * Math.Clamp(lower * 2 - 1, 0, 1) * 0.30;
                uint v = p;
                if (cover > 0)
                {
                    double shade = 0.62 + 0.22 * Math.Clamp(1 - (y + 0.5 - r.Top) / (7 * view.Scale), 0, 1);
                    v = GraphRenderer.Mix(v, 0x04070D, shade * cover);
                }
                if (lip > 0) v = GraphRenderer.Mix(v, 0xFFFFFF, lip);
                if (v != p) p = 0xFF000000 | v;
            }
        }
    }

    /// <param name="clean">The panel without graphs, for the corners.</param>
    public void Draw(LayeredSurface surface, ReadOnlySpan<uint> clean, string kind, GraphData? data, Rect r, double radius, bool hover)
    {
        _renderer.OnLight = false;
        int w = r.Width, h = r.Height, stride = surface.Width;
        uint* px = surface.Bits + r.Top * stride + r.Left;
        uint main = ColorOf(kind == "net" ? "down" : kind);
        if (data != null) _renderer.Render(data, px, stride, w, h, ColorOf, view.Scale);

        // A soft reflection on the screen, and the corners cut round again.
        int corner = (int)Math.Ceiling(radius);
        for (int y = 0; y < h; y++)
        {
            double t = (y + 0.5) / h;
            double shine = (t < 0.42 ? 0.13 - 0.18 * t : 0) + (hover ? 0.05 : 0);
            uint* row = px + y * stride;
            for (int x = 0; x < w; x++)
            {
                uint v = shine > 0 ? GraphRenderer.Mix(row[x], 0xFFFFFF, shine) : row[x];
                if ((x < corner || x >= w - corner) && (y < corner || y >= h - corner))
                {
                    double cover = ShapeMath.Coverage(ShapeMath.RoundRectDistance(r.Left + x + 0.5, r.Top + y + 0.5, r, radius));
                    if (cover < 1) v = GraphRenderer.Mix(clean[(r.Top + y) * stride + r.Left + x], v, cover);
                }
                row[x] = 0xFF000000 | v;
            }
        }
        if (data == null) return;

        double tx = r.Left + 5 * view.Scale, ty = r.Top + 2 * view.Scale;
        var label = TextMask.Get(data.Label, view.Font(7.5, C.FW_SEMIBOLD));
        var value = TextMask.Get(data.Value, view.Font(8, C.FW_SEMIBOLD), Math.Max(1, w - view.S(8)));
        double baseline = Math.Max(label.Height, value.Height);
        label.DrawShadowed(surface, tx, ty + (baseline - label.Height) / 2, GraphRenderer.Mix(main, 0xFFFFFF, 0.45), view.Scale);
        double vx = tx + label.Width + 4 * view.Scale;
        // Long values (network) go below the label when both don't fit side by side.
        if (vx + value.Width > r.Right - 3 * view.Scale) value.DrawShadowed(surface, tx, ty + label.Height * 0.9, view.Config.Dock.Colors.Text, view.Scale);
        else value.DrawShadowed(surface, vx, ty + (baseline - value.Height) / 2, view.Config.Dock.Colors.Text, view.Scale);
    }

    /// <summary>The graph at the bottom of a recess in the panel.</summary>
    public void DrawSoft(LayeredSurface surface, string kind, GraphData? data, Rect r, NeuSkin skin, bool hover)
    {
        var p = skin.Palette;
        _renderer.OnLight = !p.IsDark;
        uint* px = surface.Bits + r.Top * surface.Width + r.Left;
        uint floor = hover ? NeuPalette.Mix(p.Floor, p.Accent, 0.10) : p.Floor, main = ColorOf(kind == "net" ? "down" : kind);
        for (int y = 0; y < r.Height; y++) new Span<uint>(px + y * surface.Width, r.Width).Fill(floor);
        if (data != null) _renderer.Render(data, px, surface.Width, r.Width, r.Height, ColorOf, view.Scale);
        for (int y = 0; y < r.Height; y++)
            foreach (ref uint c in new Span<uint>(px + y * surface.Width, r.Width)) c |= 0xFF000000;
        Neu.Sink(surface, r, Math.Max(4 * view.Scale, view.SoftRadius - view.S(9)), Math.Min(view.SoftDepth, 5 * view.Scale) * 0.7, skin);
        if (data == null) return;

        double tx = r.Left + 7 * view.Scale, ty = r.Top + 3 * view.Scale;
        var label = TextMask.Get(data.Label, view.Font(7.5, C.FW_SEMIBOLD));
        var value = TextMask.Get(data.Value, view.Font(8, C.FW_SEMIBOLD), Math.Max(1, r.Width - view.S(12)));
        double baseline = Math.Max(label.Height, value.Height), vx = tx + label.Width + 4 * view.Scale;
        label.Draw(surface, tx, ty + (baseline - label.Height) / 2, NeuPalette.Readable(main, floor, 3.5));
        if (vx + value.Width > r.Right - 4 * view.Scale) value.Draw(surface, tx, ty + label.Height * 0.9, p.Text);
        else value.Draw(surface, vx, ty + (baseline - value.Height) / 2, p.Text);
    }

    public static string FullName(string kind) => L.T(kind switch
    {
        "cpu" => "Processor usage",
        "cpufreq" => "Processor frequency",
        "cputemp" => "Processor temperature",
        "gpu" => "Graphics card usage",
        "ram" => "Memory usage",
        "net" => "Network: download and upload",
        "audio" => "Sound",
        _ => kind,
    });
}

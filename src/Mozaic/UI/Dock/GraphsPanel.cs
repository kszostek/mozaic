using Mozaic.Core;
using Mozaic.Core.Config;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>The performance graphs, each on a small dark screen set into the glass.</summary>
internal sealed unsafe class GraphsPanel : DockPanel
{
    private readonly GraphRenderer _renderer = new();
    private int _hover = -1;

    public GraphsPanel(DockView view) : base(view, "Mozaic dock graphs") { }

    /// <summary>The graphs that fit, left to right.</summary>
    public List<string> Kinds { get; } = new();

    private int Pad => V.S(9);
    private int Gap => V.S(6);
    private int GraphWidth => V.S(V.Data.Dock.GraphWidth);

    public override double RestWidth => WidthFor(Kinds.Count);

    public double WidthFor(int count) => count == 0 ? 0 : 2 * Pad + count * GraphWidth + (count - 1) * Gap;

    private Rect Screen(int i)
    {
        int left = V.ShadowRoom + Pad + i * (GraphWidth + Gap), top = V.PanelTop - OriginY + V.S(8);
        return new Rect(left, top, left + GraphWidth, V.PanelBottom - OriginY - V.S(8));
    }

    private BarColors Colors => V.Data.Config.Bar?.Colors ?? s_defaults;
    private static readonly BarColors s_defaults = new();

    private uint ColorOf(string series) => Colors.GraphColors.TryGetValue(series, out var c) ? c : 0x3B82F6;

    protected override bool Render(long now)
    {
        double radius = 6 * V.Scale;
        DrawGlass(RestWidth, Kinds.Count, () =>
        {
            for (int i = 0; i < Kinds.Count; i++) Engrave(Screen(i), radius);
        });
        for (int i = 0; i < Kinds.Count; i++) DrawGraph(Kinds[i], Screen(i), radius, i == _hover);
        UpdateTip();
        return false;
    }

    /// <summary>A recess in the glass: dark, with a shadow along its upper edge and light on the lower one.</summary>
    private void Engrave(Rect r, double radius)
    {
        for (int y = r.Top - 1; y <= r.Bottom; y++)
        {
            for (int x = r.Left - 1; x <= r.Right; x++)
            {
                if (x < 0 || y < 0 || x >= Surface.Width || y >= Surface.Height) continue;
                double d = ShapeMath.RoundRectDistance(x + 0.5, y + 0.5, r, radius);
                double cover = ShapeMath.Coverage(d);
                ref uint p = ref Surface.Bits[y * Surface.Width + x];
                double lower = (y + 0.5 - r.Top) / r.Height;
                // The bright lower lip lies just outside of the recess.
                double lip = Math.Clamp(1 - Math.Abs(d - 0.8), 0, 1) * Math.Clamp(lower * 2 - 1, 0, 1) * 0.30;
                uint v = p;
                if (cover > 0)
                {
                    double shade = 0.62 + 0.22 * Math.Clamp(1 - (y + 0.5 - r.Top) / (7 * V.Scale), 0, 1);
                    v = GraphRenderer.Mix(v, 0x04070D, shade * cover);
                }
                if (lip > 0) v = GraphRenderer.Mix(v, 0xFFFFFF, lip);
                if (v != p) p = 0xFF000000 | v;
            }
        }
    }

    private void DrawGraph(string kind, Rect r, double radius, bool hover)
    {
        var data = V.Data.Graph(kind);
        int w = r.Width, h = r.Height, stride = Surface.Width;
        uint* px = Surface.Bits + r.Top * stride + r.Left;
        uint main = ColorOf(kind == "net" ? "down" : kind);
        if (data != null) _renderer.Render(data, px, stride, w, h, ColorOf, V.Scale);

        // A soft reflection on the screen, and the corners cut round again.
        int corner = (int)Math.Ceiling(radius);
        var clean = CleanGlass;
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

        double tx = r.Left + 5 * V.Scale, ty = r.Top + 2 * V.Scale;
        var label = TextMask.Get(data.Label, V.Font(7.5, C.FW_SEMIBOLD));
        var value = TextMask.Get(data.Value, V.Font(8, C.FW_SEMIBOLD), Math.Max(1, w - V.S(8)));
        double baseline = Math.Max(label.Height, value.Height);
        label.DrawShadowed(Surface, tx, ty + (baseline - label.Height) / 2, GraphRenderer.Mix(main, 0xFFFFFF, 0.45), V.Scale);
        double vx = tx + label.Width + 4 * V.Scale;
        // Long values (network) go below the label when both don't fit side by side.
        if (vx + value.Width > r.Right - 3 * V.Scale) value.DrawShadowed(Surface, tx, ty + label.Height * 0.9, V.Data.Dock.Colors.Text, V.Scale);
        else value.DrawShadowed(Surface, vx, ty + (baseline - value.Height) / 2, V.Data.Dock.Colors.Text, V.Scale);
    }

    private static string FullName(string kind) => L.T(kind switch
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

    private void UpdateTip()
    {
        if (_hover < 0 || _hover >= Kinds.Count)
        {
            Tip = null;
            return;
        }
        var r = Screen(_hover);
        var value = V.Data.Graph(Kinds[_hover])?.Value ?? "";
        Tip = new DockTipInfo(FullName(Kinds[_hover]), value.Length > 0 ? new[] { value } : Array.Empty<string>(), OriginX + r.CenterX, V.PanelTop);
    }

    private int GraphAt(int x) => Enumerable.Range(0, Kinds.Count).FirstOrDefault(i => x - OriginX >= Screen(i).Left && x - OriginX < Screen(i).Right, -1);

    protected override void OnMove(int x, int y)
    {
        int i = GraphAt(x);
        if (i == _hover) return;
        _hover = i;
        Refresh();
    }

    protected override void OnLeave()
    {
        _hover = -1;
        Refresh();
    }

    protected override void OnButton(uint msg, int x, int y)
    {
        if (msg == C.WM_LBUTTONUP) V.Data.Actions?.OpenTaskManager();
        else if (msg == C.WM_RBUTTONUP) V.Data.Actions?.DockMenu(x, y);
    }
}

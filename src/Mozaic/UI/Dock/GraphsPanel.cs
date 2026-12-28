using Mozaic.Core;
using Mozaic.Native;

namespace Mozaic.UI;

/// <summary>The performance graphs, each on a small dark screen set into the glass.</summary>
internal sealed class GraphsPanel : DockPanel
{
    private readonly GraphScreens _screens;
    private int _hover = -1;

    public GraphsPanel(DockView view) : base(view, "Mozaic dock graphs") => _screens = new GraphScreens(view);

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

    protected override bool Render(long now)
    {
        var skin = V.Data.Skin;
        if (skin != null)
        {
            DrawGlass(RestWidth, Kinds.Count);
            for (int i = 0; i < Kinds.Count; i++) _screens.DrawSoft(Surface, Kinds[i], V.Data.Graph(Kinds[i]), Screen(i), skin, i == _hover);
            UpdateTip();
            return false;
        }
        double radius = 6 * V.Scale;
        DrawGlass(RestWidth, Kinds.Count, () =>
        {
            for (int i = 0; i < Kinds.Count; i++) _screens.Engrave(Surface, Screen(i), radius);
        });
        for (int i = 0; i < Kinds.Count; i++) _screens.Draw(Surface, CleanGlass, Kinds[i], V.Data.Graph(Kinds[i]), Screen(i), radius, i == _hover);
        UpdateTip();
        return false;
    }

    private void UpdateTip()
    {
        if (_hover < 0 || _hover >= Kinds.Count)
        {
            Tip = null;
            return;
        }
        var r = Screen(_hover);
        var value = V.Data.Graph(Kinds[_hover])?.Value ?? "";
        Tip = new DockTipInfo(GraphScreens.FullName(Kinds[_hover]), value.Length > 0 ? new[] { value } : Array.Empty<string>(), OriginX + r.CenterX, V.PanelTop);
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

using Mozaic.Core;
using Mozaic.Native;

namespace Mozaic.UI;

/// <summary>One panel of the side column: a window of its own, drawn again only when something on it changed.</summary>
internal abstract class SidePanel(SideView view, string name) : GlassPanel(view, "Mozaic side column " + name)
{
    protected readonly SideView V = view;

    /// <summary>"graphs", "calendar" or "events", as in the config.</summary>
    public string Name => name;

    /// <summary>Where the panel is on the screen.</summary>
    public Rect Place { get; private set; }

    public void MoveTo(Rect place)
    {
        if (place == Place) return;
        Place = place;
        Refresh();
    }

    protected override void RequestFrame() => V.Data.Actions?.RequestFrame();

    protected void DrawGlass(object? engravingKey = null, Action? engrave = null) =>
        DrawGlass(Place.Left, Place.Top, Place.Width, Place.Height, null, engravingKey, engrave);

    /// <summary>The panel in its surface.</summary>
    protected Rect Inside => Rect.FromSize(V.ShadowRoom, V.ShadowRoom, Place.Width, Place.Height);

    /// <summary>From the screen into the surface.</summary>
    protected (int X, int Y) Local(int x, int y) => (x - Origin.X, y - Origin.Y);

    /// <summary>Text on the panel: on glass with a dark edge below it.</summary>
    protected void Write(TextMask text, double x, double y, uint color, double opacity = 1, int clipTop = 0, int clipBottom = int.MaxValue)
    {
        if (V.Skin == null) text.Draw(Surface, x, y + Math.Max(1, V.Scale), 0x000000, 0.45 * opacity, clipTop, clipBottom);
        text.Draw(Surface, x, y, color, opacity, clipTop, clipBottom);
    }

    protected void WriteCentered(TextMask text, double cx, double cy, uint color, double opacity = 1) =>
        Write(text, cx - text.Width / 2.0, cy - text.Height / 2.0, color, opacity);

    /// <summary>The background of something the mouse is on.</summary>
    protected void Highlight(double left, double top, double right, double bottom, double radius, double strength = 1)
    {
        if (V.Skin is { } skin) Glass.Pill(Surface, left, top, right, bottom, radius, skin.Palette.Accent, 0.13 * strength);
        else Glass.Pill(Surface, left, top, right, bottom, radius, 0xFFFFFF, 0.13 * strength);
    }

    protected override void OnButton(uint msg, int x, int y)
    {
        if (msg == C.WM_RBUTTONUP) V.Data.Actions?.Menu(x, y);
    }
}

/// <summary>The performance graphs, one below the other.</summary>
internal sealed class SideGraphs : SidePanel
{
    private readonly GraphScreens _screens;
    private bool _all = true;
    private int _hover = -1;

    public SideGraphs(SideView view) : base(view, "graphs") => _screens = new GraphScreens(view);

    /// <summary>The graphs there is room for, top to bottom.</summary>
    public List<string> Kinds { get; } = new();

    private int Pad => V.S(8);
    private int Gap => V.S(6);
    private int GraphHeight => V.S(V.Side.GraphHeight);

    public int HeightFor(int count) => count == 0 ? 0 : 2 * Pad + count * GraphHeight + (count - 1) * Gap;

    private Rect Screen(int i)
    {
        var r = Inside;
        int top = r.Top + Pad + i * (GraphHeight + Gap);
        return new Rect(r.Left + Pad, top, r.Right - Pad, top + GraphHeight);
    }

    public override void Refresh()
    {
        _all = true;
        base.Refresh();
    }

    /// <summary>Only the graph of the sound changed (30 times a second).</summary>
    public void RefreshAudio()
    {
        if (!Kinds.Contains("audio")) return;
        bool all = _all;
        Refresh();
        _all = all;
    }

    protected override bool Render(long now)
    {
        double radius = 7 * V.Scale;
        if (_all)
        {
            DrawGlass(Kinds.Count, V.Skin != null ? null : () =>
            {
                for (int i = 0; i < Kinds.Count; i++) _screens.Engrave(Surface, Screen(i), radius);
            });
        }
        for (int i = 0; i < Kinds.Count; i++)
        {
            if (!_all && Kinds[i] != "audio") continue;
            var r = Screen(i);
            if (!_all) RestoreGlass(r);
            var data = V.Data.Graph(Kinds[i]);
            if (V.Skin is { } skin) _screens.DrawSoft(Surface, Kinds[i], data, r, skin, i == _hover);
            else _screens.Draw(Surface, CleanGlass, Kinds[i], data, r, radius, i == _hover);
        }
        _all = false;
        return false;
    }

    protected override void OnMove(int x, int y)
    {
        var (lx, ly) = Local(x, y);
        int i = Enumerable.Range(0, Kinds.Count).FirstOrDefault(i => Screen(i).Contains(lx, ly), -1);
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
        else base.OnButton(msg, x, y);
    }
}

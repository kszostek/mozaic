using Mozaic.Core;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>What the label above the dock says and what it points at (screen coordinates).</summary>
internal sealed record DockTipInfo(string Title, IReadOnlyList<string> Lines, double CenterX, double Top);

/// <summary>
/// One glass panel of the dock: a layered window of its own, so a graph that changes 30 times a second or a
/// growing icon only repaints its panel.
/// </summary>
internal abstract class DockPanel(DockView view, string title) : GlassPanel(view, title)
{
    protected readonly DockView V = view;
    private int _shift;

    /// <summary>Left edge of the glass when nothing is magnified.</summary>
    public double Left { get; private set; }

    /// <summary>Width of the glass when nothing is magnified and nothing appears or disappears.</summary>
    public abstract double RestWidth { get; }

    /// <summary>Where the glass is right now.</summary>
    public virtual (double Left, double Right) Extent => (Left, Left + RestWidth);

    /// <summary>Label for the thing under the mouse, or null.</summary>
    public DockTipInfo? Tip { get; protected set; }

    public override (int X, int Y) Origin => (OriginX + _shift, OriginY);

    public void MoveTo(double left)
    {
        if (Math.Abs(left - Left) < 0.01) return;
        Left = left;
        Refresh();
    }

    /// <summary>Moves the finished picture sideways (a neighbor is growing).</summary>
    public void Shift(int dx) => _shift = dx;

    protected override void RequestFrame() => V.Data.Actions?.RequestFrame();

    /// <summary>
    /// Prepares the surface for a panel that is not magnified: the glass, and below it an invisible strip down to
    /// the edge of the screen (the mouse pushed against the edge still hits the dock).
    /// </summary>
    protected void DrawGlass(double width, object? engravingKey = null, Action? engrave = null) =>
        DrawGlass((int)Math.Round(Left), V.PanelTop, width, V.PanelHeight, V.Area.Bottom, engravingKey, engrave);
}

/// <summary>A small glass bubble with the name of what is under the mouse.</summary>
internal sealed class DockTip : Win32Window
{
    private readonly DockView _v;
    private readonly LayeredSurface _surface = new();
    private DockTipInfo? _info;
    private NeuSkin? _skin;
    private (int, int) _at;
    private bool _visible;

    public DockTip(DockView view)
    {
        _v = view;
        if (view.Headless) return;
        Create(C.WS_EX_LAYERED | C.WS_EX_TRANSPARENT | C.WS_EX_TOOLWINDOW | C.WS_EX_NOACTIVATE | C.WS_EX_TOPMOST, C.WS_POPUP,
            "Mozaic dock label", new Rect(0, 0, 1, 1));
    }

    public override (LayeredSurface Pixels, int X, int Y)? Picture => _info != null ? (_surface, Origin.X, Origin.Y) : null;
    public (int X, int Y) Origin => _at;

    public void Update(DockTipInfo? info)
    {
        if (info == null)
        {
            _info = null;
            if (!_visible) return;
            _visible = false;
            if (IsAlive) User32.ShowWindow(Handle, C.SW_HIDE);
            return;
        }
        bool same = _info != null && _info.Title == info.Title && _info.Lines.SequenceEqual(info.Lines) && _skin == _v.Data.Skin;
        _info = info;
        _skin = _v.Data.Skin;
        if (!same) Draw(info);
        int room = _v.ShadowRoom;
        int x = (int)Math.Round(info.CenterX - _surface.Width / 2.0), y = (int)Math.Round(info.Top) - _v.S(6) + room - _surface.Height;
        x = Math.Clamp(x, _v.Area.Left - room, Math.Max(_v.Area.Left - room, _v.Area.Right + room - _surface.Width));
        if (same && _visible && _at == (x, y)) return;
        _at = (x, y);
        if (_v.Headless) return;
        _surface.Present(Handle, x, y);
        if (_visible) return;
        _visible = true;
        User32.SetWindowPos(Handle, C.HWND_TOPMOST, 0, 0, 0, 0, C.SWP_NOMOVE | C.SWP_NOSIZE | C.SWP_NOACTIVATE | C.SWP_SHOWWINDOW);
    }

    private void Draw(DockTipInfo info)
    {
        int max = _v.S(420), room = _v.ShadowRoom, padX = _v.S(12), padY = _v.S(6), gap = _v.S(2);
        var rows = new List<TextMask> { TextMask.Get(info.Title, _v.Font(10, C.FW_SEMIBOLD), max) };
        foreach (var line in info.Lines) rows.Add(TextMask.Get(line, _v.Font(9, C.FW_NORMAL), max));
        int w = rows.Max(r => r.Width) + 2 * padX, h = rows.Sum(r => r.Height) + (rows.Count - 1) * gap + 2 * padY;
        _surface.Resize(w + 2 * room, h + 2 * room);
        _surface.Clear();
        double radius = Math.Min(h / 2.0, 12 * _v.Scale);
        // No blurred backdrop up here (windows are behind it): darker, less transparent glass.
        var style = _v.Style with { TintOpacity = 0.93, Radius = radius };
        if (_skin != null) Neu.Panel(_surface, room, room, room + w, room + h, radius, _v.SoftDepth, _skin, true);
        else Glass.Panel(_surface, room, room, room + w, room + h, style, null, 0, 0);
        double y = room + padY;
        uint text = _skin?.Palette.Text ?? _v.Data.Dock.Colors.Text;
        for (int i = 0; i < rows.Count; i++)
        {
            double x = i == 0 && rows.Count == 1 ? room + (w - rows[0].Width) / 2.0 : room + padX;
            if (_skin != null) rows[i].Draw(_surface, x, y, i == 0 ? text : _skin.Palette.Dim);
            else if (i == 0) rows[i].DrawShadowed(_surface, x, y, text, _v.Scale);
            else rows[i].Draw(_surface, x, y, text, 0.75);
            y += rows[i].Height + gap;
        }
    }

    protected override void OnDestroyed() => _surface.Dispose();
}

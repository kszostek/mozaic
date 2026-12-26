using Mozaic.Core;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>What the label above the dock says and what it points at (screen coordinates).</summary>
internal sealed record DockTipInfo(string Title, IReadOnlyList<string> Lines, double CenterX, double Top);

/// <summary>
/// One glass panel of the dock: a layered window of its own, so a graph that changes 30 times a second or a
/// growing icon only repaints its panel. Coordinates are screen coordinates unless noted otherwise.
/// </summary>
internal abstract unsafe class DockPanel : Win32Window
{
    protected readonly DockView V;
    protected readonly LayeredSurface Surface = new();
    private uint[] _glass = Array.Empty<uint>();
    private (int, int, int, int, GlassStyle, Backdrop?) _glassKey;
    private bool _dirty = true, _animating, _shown, _visible, _tracking;
    private int _shift, _presentedShift;

    protected DockPanel(DockView view, string title)
    {
        V = view;
        if (view.Headless) return;
        Create(C.WS_EX_LAYERED | C.WS_EX_TOOLWINDOW | C.WS_EX_NOACTIVATE | C.WS_EX_TOPMOST, C.WS_POPUP, title, new Rect(0, 0, 1, 1));
    }

    /// <summary>Screen position of the surface's first pixel.</summary>
    protected int OriginX { get; set; }
    protected int OriginY { get; set; }

    /// <summary>Left edge of the glass when nothing is magnified.</summary>
    public double Left { get; private set; }

    /// <summary>Width of the glass when nothing is magnified and nothing appears or disappears.</summary>
    public abstract double RestWidth { get; }

    /// <summary>Where the glass is right now.</summary>
    public virtual (double Left, double Right) Extent => (Left, Left + RestWidth);

    /// <summary>Label for the thing under the mouse, or null.</summary>
    public DockTipInfo? Tip { get; protected set; }

    public LayeredSurface Picture => Surface;
    public (int X, int Y) Origin => (OriginX + _shift, OriginY);

    public void MoveTo(double left)
    {
        if (Math.Abs(left - Left) < 0.01) return;
        Left = left;
        Refresh();
    }

    /// <summary>Moves the finished picture sideways (a neighbor is growing).</summary>
    public void Shift(int dx) => _shift = dx;

    public void SetShown(bool shown)
    {
        if (shown == _shown) return;
        _shown = shown;
        if (shown)
        {
            Refresh();
            return;
        }
        _visible = false;
        if (IsAlive) User32.ShowWindow(Handle, C.SW_HIDE);
    }

    /// <summary>The content changed: draw it again with the next frame.</summary>
    public void Refresh()
    {
        _dirty = true;
        V.Data.Actions?.RequestFrame();
    }

    /// <summary>Draws the panel if it has to; true while it is animating.</summary>
    public bool Frame(long now)
    {
        if (!_shown && !V.Headless) return false;
        bool draw = _dirty || _animating;
        if (draw)
        {
            _dirty = false;
            _animating = Render(now);
        }
        if (!V.Headless && (draw || _shift != _presentedShift))
        {
            Surface.Present(Handle, OriginX + _shift, OriginY);
            _presentedShift = _shift;
            if (!_visible)
            {
                _visible = true;
                User32.SetWindowPos(Handle, C.HWND_TOPMOST, 0, 0, 0, 0, C.SWP_NOMOVE | C.SWP_NOSIZE | C.SWP_NOACTIVATE | C.SWP_SHOWWINDOW);
            }
        }
        return _animating;
    }

    protected abstract bool Render(long now);

    /// <summary>
    /// Prepares the surface for a panel that is not magnified: the glass, and below it an invisible strip down to
    /// the edge of the screen (the mouse pushed against the edge still hits the dock). <paramref name="engrave"/>
    /// adds what never changes; all of it is drawn once and then copied.
    /// </summary>
    protected void DrawGlass(double width, object? engravingKey = null, Action? engrave = null)
    {
        int room = V.ShadowRoom, left = (int)Math.Round(Left);
        OriginX = left - room;
        OriginY = V.PanelTop - room;
        int w = (int)Math.Ceiling(width) + 2 * room, h = V.Area.Bottom - OriginY;
        Surface.Resize(w, h);
        var key = (w, h, OriginX, HashCode.Combine(engravingKey), V.Style, V.Backdrop);
        if (key != _glassKey || _glass.Length != w * h)
        {
            _glassKey = key;
            Surface.Clear();
            Glass.Panel(Surface, room, room, room + width, room + V.PanelHeight, V.Style, V.Backdrop, OriginX, OriginY);
            engrave?.Invoke();
            Touchable(room, V.PanelTop - OriginY, room + (int)width, h);
            _glass = new Span<uint>(Surface.Bits, w * h).ToArray();
            return;
        }
        _glass.AsSpan().CopyTo(new Span<uint>(Surface.Bits, w * h));
    }

    /// <summary>The glass without anything on it (same layout as the surface).</summary>
    protected ReadOnlySpan<uint> CleanGlass => _glass;

    /// <summary>Completely transparent pixels let clicks through; these get the faintest possible color.</summary>
    protected void Touchable(int left, int top, int right, int bottom)
    {
        left = Math.Max(0, left);
        right = Math.Min(Surface.Width, right);
        for (int y = Math.Max(0, top); y < Math.Min(Surface.Height, bottom); y++)
        {
            uint* row = Surface.Bits + y * Surface.Width;
            for (int x = left; x < right; x++)
                if (row[x] >> 24 == 0) row[x] = 0x01000000;
        }
    }

    // Mouse, in screen coordinates.
    protected virtual void OnMove(int x, int y) { }
    protected virtual void OnLeave() { }
    protected virtual void OnButton(uint msg, int x, int y) { }
    protected virtual void OnWheel(int steps) { }

    protected override void OnDestroyed() => Surface.Dispose();

    protected override bool WndProc(uint msg, IntPtr wParam, IntPtr lParam, out IntPtr result)
    {
        if (NoActivate(msg, out result)) return true;
        result = 0;
        switch (msg)
        {
            case C.WM_MOUSEMOVE:
                if (!_tracking)
                {
                    var tme = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = C.TME_LEAVE, hwndTrack = Handle };
                    _tracking = User32.TrackMouseEvent(&tme);
                }
                OnMove(Origin.X + LoWord(lParam), Origin.Y + HiWord(lParam));
                return true;
            case C.WM_MOUSELEAVE:
                _tracking = false;
                OnLeave();
                return true;
            case C.WM_LBUTTONDOWN or C.WM_LBUTTONUP or C.WM_LBUTTONDBLCLK or C.WM_RBUTTONDOWN or C.WM_RBUTTONUP or C.WM_MBUTTONDOWN or C.WM_MBUTTONUP:
                OnButton(msg, Origin.X + LoWord(lParam), Origin.Y + HiWord(lParam));
                return true;
            case C.WM_MOUSEWHEEL:
                OnWheel(HiWord(wParam) / 120);
                return true;
            case C.WM_DPICHANGED:
                return true; // laid out again with the display change
        }
        return false;
    }
}

/// <summary>A small glass bubble with the name of what is under the mouse.</summary>
internal sealed class DockTip : Win32Window
{
    private readonly DockView _v;
    private readonly LayeredSurface _surface = new();
    private DockTipInfo? _info;
    private (int, int) _at;
    private bool _visible;

    public DockTip(DockView view)
    {
        _v = view;
        if (view.Headless) return;
        Create(C.WS_EX_LAYERED | C.WS_EX_TRANSPARENT | C.WS_EX_TOOLWINDOW | C.WS_EX_NOACTIVATE | C.WS_EX_TOPMOST, C.WS_POPUP,
            "Mozaic dock label", new Rect(0, 0, 1, 1));
    }

    public LayeredSurface Picture => _surface;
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
        bool same = _info != null && _info.Title == info.Title && _info.Lines.SequenceEqual(info.Lines);
        _info = info;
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
        // No blurred backdrop up here (windows are behind it): darker, less transparent glass.
        var style = _v.Style with { TintOpacity = 0.93, Radius = Math.Min(h / 2.0, 12 * _v.Scale) };
        Glass.Panel(_surface, room, room, room + w, room + h, style, null, 0, 0);
        double y = room + padY;
        uint text = _v.Data.Dock.Colors.Text;
        for (int i = 0; i < rows.Count; i++)
        {
            double x = i == 0 && rows.Count == 1 ? room + (w - rows[0].Width) / 2.0 : room + padX;
            if (i == 0) rows[i].DrawShadowed(_surface, x, y, text, _v.Scale);
            else rows[i].Draw(_surface, x, y, text, 0.75);
            y += rows[i].Height + gap;
        }
    }

    protected override void OnDestroyed() => _surface.Dispose();
}

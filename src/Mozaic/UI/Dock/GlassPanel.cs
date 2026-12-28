using Mozaic.Core;
using Mozaic.Core.Config;
using Mozaic.Core.Neumorphism;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>What the dock and the side column of one monitor have in common: place, scaling and looks.</summary>
internal abstract class GlassView
{
    public abstract MozaicConfig Config { get; }
    /// <summary>The neumorphic skin, or null for the glass.</summary>
    public abstract NeuSkin? Skin { get; }

    public Rect Area { get; set; }
    public int Dpi { get; set; } = 96;
    public Backdrop? Backdrop { get; set; }
    /// <summary>Nothing is put on the screen: the pictures are only rendered (--render-dock).</summary>
    public bool Headless { get; init; }

    public double Scale => Dpi / 96.0;
    public int S(double v) => (int)Math.Round(v * Dpi / 96.0);

    public int ShadowRoom => (int)Math.Ceiling(Skin != null ? Relief.Reach(SoftDepth) + 1 : Glass.ShadowRoom * Scale);

    /// <summary>How far the panels rise in the neumorphic skin, and their corner radius.</summary>
    public double SoftDepth => Math.Min(Skin?.Depth ?? 0, 7) * Scale;
    public double SoftRadius => Math.Min((Skin?.Radius ?? 0) + 4, 30) * Scale;

    public virtual GlassStyle Style => new(Config.Dock.Colors.Background, Config.Dock.Opacity / 100.0, 20 * Scale, Scale);

    public IntPtr Font(double points, int weight) => Fonts.Get(Config.Font.Family, points, Dpi, weight);
}

/// <summary>
/// A layered window with a picture of its own, drawn again only when something on it changed. Coordinates are
/// screen coordinates unless noted otherwise.
/// </summary>
internal abstract unsafe class GlassPanel : Win32Window
{
    protected readonly LayeredSurface Surface = new();
    private readonly GlassView _view;
    private readonly bool _headless;
    private uint[] _glass = Array.Empty<uint>();
    private (int, int, int, int, int, GlassStyle, Backdrop?, NeuSkin?) _glassKey;
    private bool _dirty = true, _animating, _shown, _visible, _tracking;
    private (int, int) _presentedAt;
    private int _wheel;

    protected GlassPanel(GlassView view, string title)
    {
        _view = view;
        _headless = view.Headless;
        if (_headless) return;
        Create(C.WS_EX_LAYERED | C.WS_EX_TOOLWINDOW | C.WS_EX_NOACTIVATE | C.WS_EX_TOPMOST, C.WS_POPUP, title, new Rect(0, 0, 1, 1));
    }

    /// <summary>Screen position of the surface's first pixel.</summary>
    protected int OriginX { get; set; }
    protected int OriginY { get; set; }

    public virtual (int X, int Y) Origin => (OriginX, OriginY);
    public override (LayeredSurface Pixels, int X, int Y)? Picture => (Surface, Origin.X, Origin.Y);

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
    public virtual void Refresh()
    {
        _dirty = true;
        RequestFrame();
    }

    protected abstract void RequestFrame();

    /// <summary>Draws the panel if it has to; true while it is animating.</summary>
    public bool Frame(long now)
    {
        if (!_shown && !_headless) return false;
        bool draw = _dirty || _animating;
        if (draw)
        {
            _dirty = false;
            _animating = Render(now);
        }
        if (!_headless && (draw || Origin != _presentedAt))
        {
            Surface.Present(Handle, Origin.X, Origin.Y);
            _presentedAt = Origin;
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
    /// Prepares the surface: the glass (or the raised panel of the skin) at a place on the screen, and with
    /// <paramref name="bottom"/> an invisible strip that also belongs to it, down to there.
    /// <paramref name="engrave"/> adds what never changes; all of it is drawn once and then copied.
    /// </summary>
    protected void DrawGlass(int left, int top, double width, double height, int? bottom = null, object? engravingKey = null, Action? engrave = null)
    {
        int room = _view.ShadowRoom;
        OriginX = left - room;
        OriginY = top - room;
        int w = (int)Math.Ceiling(width) + 2 * room, h = bottom - OriginY ?? (int)Math.Ceiling(height) + 2 * room;
        Surface.Resize(w, h);
        var skin = _view.Skin;
        var key = (w, h, OriginX, OriginY, HashCode.Combine(engravingKey, height), _view.Style, _view.Backdrop, skin);
        if (key != _glassKey || _glass.Length != w * h)
        {
            _glassKey = key;
            Surface.Clear();
            if (skin != null) Neu.Panel(Surface, room, room, room + width, room + height, _view.SoftRadius, _view.SoftDepth, skin, !skin.Desk);
            else Glass.Panel(Surface, room, room, room + width, room + height, _view.Style, _view.Backdrop, OriginX, OriginY);
            engrave?.Invoke();
            Touchable(room, room, room + (int)width, bottom != null ? h : room + (int)height);
            _glass = new Span<uint>(Surface.Bits, w * h).ToArray();
            return;
        }
        _glass.AsSpan().CopyTo(new Span<uint>(Surface.Bits, w * h));
    }

    /// <summary>Wipes a part of the surface: the glass as it was drawn last.</summary>
    protected void RestoreGlass(Rect r)
    {
        for (int y = r.Top; y < r.Bottom; y++)
            _glass.AsSpan(y * Surface.Width + r.Left, r.Width).CopyTo(new Span<uint>(Surface.Bits + y * Surface.Width + r.Left, r.Width));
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
                // Touchpads and some mice turn it in small steps.
                _wheel += HiWord(wParam);
                if (_wheel / 120 is var steps and not 0) OnWheel(steps);
                _wheel %= 120;
                return true;
            case C.WM_DPICHANGED:
                return true; // laid out again with the display change
        }
        return false;
    }
}

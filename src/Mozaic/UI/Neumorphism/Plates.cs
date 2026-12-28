using Mozaic.Core;
using Mozaic.Core.Neumorphism;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>A window of Mozaic that decorates the tiled windows and has to stay just above them.</summary>
internal interface IStacked
{
    IntPtr Handle { get; }
    /// <summary>It has something to show but is not on the screen yet; set to false when it is put there.</summary>
    bool NeedsShow { get; set; }
}

/// <summary>
/// The plates the tiled windows sit on in the neumorphic skin: raised under the active window, recessed under the
/// others. Each one consists of four click-through layered strips around the window. They lie above the windows, so
/// they can round their corners, hide the shadows Windows draws and let the shadow of a recess fall on them.
/// When the focus moves the plates rise and sink for a moment; otherwise they cost nothing.
/// </summary>
internal sealed class Plates : IDisposable
{
    private const int MoveMs = 170;

    /// <param name="Rect">The plate.</param>
    /// <param name="Cell">The part of the workspace around it that it covers with the material.</param>
    /// <param name="Opening">Where the window is.</param>
    /// <param name="Clip">Nothing is drawn outside of this (the workspace).</param>
    /// <param name="Line">Color of the line around the window.</param>
    public readonly record struct Plate(Node Window, Rect Rect, Rect Cell, Rect Opening, Rect Clip, double Height, uint? Line, int Dpi);

    private readonly Dictionary<Node, Tile> _tiles = new();
    private readonly Stack<Tile> _free = new();
    private FrameClock? _clock;

    public int Count => _tiles.Count;

    /// <summary>Shows exactly these plates.</summary>
    public void Update(List<Plate> plates, NeuSkin skin)
    {
        long now = Environment.TickCount64;
        bool moving = false;
        var seen = new HashSet<Node>();
        foreach (var p in plates)
        {
            seen.Add(p.Window);
            if (!_tiles.TryGetValue(p.Window, out var tile)) _tiles[p.Window] = tile = _free.Count > 0 ? _free.Pop() : new Tile();
            moving |= tile.Set(p, skin, now);
        }
        foreach (var key in _tiles.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _tiles[key].Hide();
            _free.Push(_tiles[key]);
            _tiles.Remove(key);
        }
        if (moving) (_clock ??= new FrameClock(Frame)).Request();
    }

    private bool Frame()
    {
        long now = Environment.TickCount64;
        bool more = false;
        foreach (var t in _tiles.Values) more |= t.Frame(now);
        return more;
    }

    public void HideAll()
    {
        foreach (var t in _tiles.Values)
        {
            t.Hide();
            _free.Push(t);
        }
        _tiles.Clear();
    }

    /// <summary>The strips from top to bottom: what is higher throws its shadow on what is lower.</summary>
    public IEnumerable<IStacked> Stacked() => _tiles.OrderByDescending(t => t.Value.Goal).ThenBy(t => t.Key.Id).SelectMany(t => t.Value.Strips);

    /// <summary>What is shown (tests).</summary>
    public IEnumerable<(Plate Plate, double Height, bool Moving)> Shown() => _tiles.Values.Select(t => (t.Current, t.Height, t.Moving));

    public void Dispose()
    {
        _clock?.Dispose();
        _clock = null;
        foreach (var t in _tiles.Values.Concat(_free)) t.Destroy();
        _tiles.Clear();
        _free.Clear();
    }

    private sealed class Tile
    {
        private readonly Strip[] _strips = { new(), new(), new(), new() };
        private Plate _plate;
        private NeuSkin? _skin;
        private double _from, _line, _lineFrom;
        private uint _lineColor;
        private long _start;

        public double Height { get; private set; }
        public bool Moving { get; private set; }
        public double Goal => _plate.Height;
        public Plate Current => _plate;
        public IEnumerable<IStacked> Strips => _strips.Where(s => s.HasContent);

        /// <summary>True while it moves to its new height.</summary>
        public bool Set(Plate p, NeuSkin skin, long now)
        {
            bool first = _skin == null;
            if (first) (Height, _line) = (0, 0);
            bool changed = first || p != _plate || skin != _skin;
            if (!changed) return Moving;
            if (!skin.Animation)
            {
                (Height, _line, Moving) = (p.Height, p.Line != null ? 1 : 0, false);
            }
            else if (first || p.Height != _plate.Height || p.Line.HasValue != _plate.Line.HasValue)
            {
                (_from, _lineFrom, _start, Moving) = (Height, _line, now, true);
            }
            if (p.Line is uint color) _lineColor = color;
            _plate = p;
            _skin = skin;
            Draw();
            return Moving;
        }

        public bool Frame(long now)
        {
            if (!Moving) return false;
            double t = Math.Clamp((now - _start) / (double)MoveMs, 0, 1), e = 1 - Math.Pow(1 - t, 3);
            Height = _from + (_plate.Height - _from) * e;
            _line = _lineFrom + ((_plate.Line != null ? 1 : 0) - _lineFrom) * e;
            if (t >= 1) Moving = false;
            Draw();
            return Moving;
        }

        private void Draw()
        {
            if (_skin is not { } skin) return;
            double s = _plate.Dpi / 96.0, depth = skin.Depth * s, opening = skin.OpeningRadius * s, line = Math.Max(1.5, 2 * s);
            var p = skin.Palette;
            var (plate, cell, hole, clip) = (_plate.Rect, _plate.Cell, _plate.Opening, _plate.Clip);
            var relief = Relief.Plate(plate, skin.Desk ? cell : default, hole, skin.Radius * s, opening, Height, depth, _lineColor, line, 0.95 * _line, p);

            // Room for the light and shadow around the plate and, inside, for what falls on the window. The same for
            // every height, so that nothing changes its size while a plate moves.
            int reach = (int)Math.Ceiling(Relief.Reach(depth)) + 1, corner = (int)Math.Ceiling(opening) + 1;
            var outer = plate.Inset(-reach);
            if (skin.Desk) outer = new Rect(Math.Min(outer.Left, cell.Left), Math.Min(outer.Top, cell.Top), Math.Max(outer.Right, cell.Right), Math.Max(outer.Bottom, cell.Bottom));
            outer = new Rect(Math.Max(outer.Left, clip.Left), Math.Max(outer.Top, clip.Top), Math.Min(outer.Right, clip.Right), Math.Min(outer.Bottom, clip.Bottom));
            int l = Math.Max(plate.Left + reach, hole.Left + corner), r = Math.Min(plate.Right - reach, hole.Right - corner);
            int t = Math.Max(plate.Top + reach, hole.Top + corner), b = Math.Min(plate.Bottom - reach, hole.Bottom - corner);
            if (l > r) l = r = Math.Clamp((l + r) / 2, outer.Left, Math.Max(outer.Left, outer.Right));
            if (t > b) t = b = Math.Clamp((t + b) / 2, outer.Top, Math.Max(outer.Top, outer.Bottom));
            _strips[0].Draw(new Rect(outer.Left, outer.Top, outer.Right, t), relief, p);
            _strips[1].Draw(new Rect(outer.Left, b, outer.Right, outer.Bottom), relief, p);
            _strips[2].Draw(new Rect(outer.Left, t, l, b), relief, p);
            _strips[3].Draw(new Rect(r, t, outer.Right, b), relief, p);
        }

        public void Hide()
        {
            _skin = null;
            Moving = false;
            foreach (var s in _strips) s.HideStrip();
        }

        public void Destroy()
        {
            foreach (var s in _strips) s.Destroy();
        }
    }

    private sealed unsafe class Strip : Win32Window, IStacked
    {
        private readonly LayeredSurface _surface = new();
        private Rect _at;
        private bool _shown;

        public Strip() => Create(C.WS_EX_LAYERED | C.WS_EX_TRANSPARENT | C.WS_EX_TOOLWINDOW | C.WS_EX_NOACTIVATE,
            C.WS_POPUP, "Mozaic plate", new Rect(0, 0, 1, 1));

        public bool HasContent { get; private set; }

        public bool NeedsShow
        {
            get => HasContent && !_shown;
            set => _shown = !value;
        }

        public override (LayeredSurface Pixels, int X, int Y)? Picture => HasContent ? (_surface, _at.Left, _at.Top) : null;

        public void Draw(Rect part, in Relief relief, NeuPalette palette)
        {
            if (part.IsEmpty)
            {
                HideStrip();
                return;
            }
            _at = part;
            _surface.Resize(part.Width, part.Height);
            _surface.Clear();
            relief.Draw(new Span<uint>(_surface.Bits, part.Width * part.Height), part.Width, part.Left, part.Top, palette);
            _surface.Present(Handle, part.Left, part.Top);
            HasContent = true;
        }

        public void HideStrip()
        {
            HasContent = false;
            if (!_shown) return;
            _shown = false;
            User32.ShowWindow(Handle, C.SW_HIDE);
        }

        protected override void OnDestroyed() => _surface.Dispose();

        protected override bool WndProc(uint msg, IntPtr wParam, IntPtr lParam, out IntPtr result)
        {
            if (NoActivate(msg, out result)) return true;
            if (msg == C.WM_NCHITTEST)
            {
                result = C.HTTRANSPARENT;
                return true;
            }
            return false;
        }
    }
}

/// <summary>The material behind everything on one monitor. The wallpaper itself is never changed.</summary>
internal sealed class DeskWindow : Win32Window
{
    private Rect _rect;
    private uint _color;

    public DeskWindow()
    {
        Create(C.WS_EX_TOOLWINDOW | C.WS_EX_NOACTIVATE, C.WS_POPUP, "Mozaic desk", new Rect(0, 0, 1, 1));
        // It covers the whole monitor, but Windows must not take it for a fullscreen application.
        User32.SetPropW(Handle, "NonRudeHWND", 1);
    }

    protected override bool Buffered => false;

    public void Show(Rect r, uint color)
    {
        if (r != _rect) User32.SetWindowPos(Handle, C.HWND_BOTTOM, r.Left, r.Top, r.Width, r.Height, C.SWP_NOACTIVATE | C.SWP_SHOWWINDOW);
        if (color != _color) Invalidate();
        (_rect, _color) = (r, color);
    }

    public void SendToBottom() => User32.SetWindowPos(Handle, C.HWND_BOTTOM, 0, 0, 0, 0, C.SWP_NOMOVE | C.SWP_NOSIZE | C.SWP_NOACTIVATE);

    protected override void OnPaint(Canvas c) => c.Fill(new Rect(0, 0, c.Width, c.Height), _color);

    protected override bool WndProc(uint msg, IntPtr wParam, IntPtr lParam, out IntPtr result) => NoActivate(msg, out result);
}

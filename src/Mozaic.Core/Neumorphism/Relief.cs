using System.Runtime.CompilerServices;

namespace Mozaic.Core.Neumorphism;

/// <summary>One rounded shape pressed out of the material, or into it. Lengths are pixels.</summary>
public readonly record struct Relief
{
    public double Left { get; init; }
    public double Top { get; init; }
    public double Right { get; init; }
    public double Bottom { get; init; }
    public double Radius { get; init; }

    /// <summary>1 = raised, 0 = flat, -1 = recessed, and everything in between.</summary>
    public double Height { get; init; }
    /// <summary>How far light and shadow reach: they are moved by this and are twice as soft.</summary>
    public double Depth { get; init; }

    /// <summary>What the shape is made of; it covers what was there before with <see cref="FillOpacity"/>.</summary>
    public uint Fill { get; init; }
    public double FillOpacity { get; init; }
    /// <summary>0..1: the surface bulges (raised) or dips (recessed); for small things like buttons.</summary>
    public double Curve { get; init; }
    /// <summary>0..1: strength of the fine lit edge of raised shapes.</summary>
    public double Rim { get; init; }

    /// <summary>It lies on something else than the material (the wallpaper): much light around it would look like a white glow.</summary>
    public bool Afloat { get; init; }

    /// <summary>A rectangle filled completely with the material before anything else is drawn.</summary>
    public Rect Ground { get; init; }

    /// <summary>An opening in the shape (a window shows through it).</summary>
    public Rect Hole { get; init; }
    public double HoleRadius { get; init; }
    /// <summary>How much of the shadow and the light of a recess also falls on what is in the opening.</summary>
    public double HoleShade { get; init; }
    public double HoleLight { get; init; }

    /// <summary>A line around the opening, or around the shape when it has none.</summary>
    public uint Line { get; init; }
    public double LineWidth { get; init; }
    public double LineOpacity { get; init; }

    /// <summary>How far outside of a raised shape its light and shadow can be seen.</summary>
    public static double Reach(double depth) => 3 * depth;

    /// <summary>
    /// A button, a panel or a recess. Small shapes get smaller shadows than <paramref name="depth"/>, so that they
    /// still look like what they are.
    /// </summary>
    public static Relief Shape(double left, double top, double right, double bottom, double radius, double height, double depth,
        NeuPalette palette, uint? fill = null, double curve = 0) => new()
    {
        Left = left, Top = top, Right = right, Bottom = bottom, Radius = radius, Height = height,
        Depth = Math.Min(depth, Math.Max(1, Math.Min(right - left, bottom - top) * 0.1)),
        Fill = fill ?? Surface(palette, height), FillOpacity = 1, Curve = curve, Rim = 0.8,
    };

    /// <summary>
    /// The plate a window sits on: the material around the window, which shows through the opening. The space around
    /// the plate (<paramref name="cell"/>) is filled with the material too, unless it is empty.
    /// </summary>
    public static Relief Plate(Rect plate, Rect cell, Rect opening, double radius, double openingRadius, double height, double depth,
        uint line, double lineWidth, double lineOpacity, NeuPalette palette) => new()
    {
        Left = plate.Left, Top = plate.Top, Right = plate.Right, Bottom = plate.Bottom, Radius = radius,
        Height = height, Depth = depth, Fill = Surface(palette, height), FillOpacity = 1, Rim = 1,
        Ground = cell, Afloat = cell.IsEmpty, Hole = opening, HoleRadius = openingRadius, HoleShade = 0.55, HoleLight = palette.IsDark ? 1 : 0.25,
        Line = line, LineWidth = lineWidth, LineOpacity = lineOpacity,
    };

    /// <summary>What is recessed gets a little darker.</summary>
    private static uint Surface(NeuPalette p, double height) => height < 0 ? NeuPalette.Mix(p.Base, p.Floor, -height) : p.Base;

    /// <summary>
    /// A blurred edge: 1 well inside, 0.5 on the edge, 0 well outside, over <paramref name="blur"/> pixels to both
    /// sides. Close to what a Gaussian blur of the shape gives, but it only needs the distance.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Soft(double distance, double blur)
    {
        double t = Math.Clamp(0.5 - distance / (2 * blur), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Signed distance to a rounded rectangle given by its center and half sizes without the corners.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double Distance(double dx, double dy, double hw, double hh, double radius)
    {
        double qx = Math.Abs(dx) - hw, qy = Math.Abs(dy) - hh;
        if (qx <= 0 || qy <= 0) return Math.Max(qx, qy) - radius;
        return Math.Sqrt(qx * qx + qy * qy) - radius;
    }

    /// <summary>
    /// Draws the part of the shape that lies on a picture. <paramref name="pixels"/> are premultiplied 0xAARRGGBB,
    /// <paramref name="width"/> wide, and its first one is at (<paramref name="originX"/>, <paramref name="originY"/>)
    /// in the coordinates of the shape. Only the columns from clipLeft to clipRight (in the picture) are touched.
    /// </summary>
    public void Draw(Span<uint> pixels, int width, int originX, int originY, NeuPalette palette, int clipLeft = 0, int clipRight = int.MaxValue)
    {
        int height = width > 0 ? pixels.Length / width : 0;
        double w = Right - Left, h = Bottom - Top;
        if (height == 0 || w <= 0 || h <= 0) return;
        double reach = Reach(Depth) + 1;
        double outer = Math.Max(Height > 0 ? reach : 0, 1) + (Hole.IsEmpty ? LineWidth : 0);
        int x0 = (int)Math.Floor(Left - outer), x1 = (int)Math.Ceiling(Right + outer), y0 = (int)Math.Floor(Top - outer), y1 = (int)Math.Ceiling(Bottom + outer);
        if (!Ground.IsEmpty) (x0, y0, x1, y1) = (Math.Min(x0, Ground.Left), Math.Min(y0, Ground.Top), Math.Max(x1, Ground.Right), Math.Max(y1, Ground.Bottom));
        x0 = Math.Max(x0 - originX, Math.Max(0, clipLeft));
        x1 = Math.Min(x1 - originX, Math.Min(width, clipRight));
        y0 = Math.Max(y0 - originY, 0);
        y1 = Math.Min(y1 - originY, height);
        if (x1 <= x0 || y1 <= y0) return;

        // Away from the corners every column looks the same, and so does every row: those are calculated once.
        double corner = Math.Max(Radius, 1) + reach + 2;
        if (!Hole.IsEmpty)
        {
            double inset = Math.Max(Math.Max(Hole.Left - Left, Right - Hole.Right), Math.Max(Hole.Top - Top, Bottom - Hole.Bottom));
            corner = Math.Max(corner, inset + HoleRadius + 2 * LineWidth + 2);
        }
        bool uniform = Curve <= 0;
        int runX0 = uniform ? (int)Math.Ceiling(Left + corner) - originX : int.MaxValue, runX1 = uniform ? (int)Math.Floor(Right - corner) - originX : 0;
        int runY0 = uniform ? (int)Math.Ceiling(Top + corner) - originY : int.MaxValue, runY1 = uniform ? (int)Math.Floor(Bottom - corner) - originY : 0;
        runX0 = Math.Max(runX0, x0);
        runX1 = Math.Min(runX1, x1);

        int n = x1 - x0;
        uint[]? rented = null;
        Span<uint> row = n <= 512 ? stackalloc uint[n] : (rented = System.Buffers.ArrayPool<uint>.Shared.Rent(n)).AsSpan(0, n);
        var painter = new Painter(this, palette);
        bool rowReady = false;
        for (int y = y0; y < y1; y++)
        {
            bool inRun = y >= runY0 && y < runY1;
            if (!inRun || !rowReady)
            {
                double py = originY + y + 0.5;
                for (int x = x0; x < x1; x++)
                {
                    if (x == runX0 && runX1 - runX0 > 1)
                    {
                        row[(x - x0)..(runX1 - x0)].Fill(painter.At(originX + x + 0.5, py));
                        x = runX1 - 1;
                        continue;
                    }
                    row[x - x0] = painter.At(originX + x + 0.5, py);
                }
                rowReady = inRun;
            }
            var target = pixels.Slice(y * width + x0, n);
            for (int i = 0; i < n; i++)
            {
                uint s = row[i], a = s >> 24;
                if (a == 255) target[i] = s;
                else if (a != 0) target[i] = Over(s, target[i]);
            }
        }
        if (rented != null) System.Buffers.ArrayPool<uint>.Shared.Return(rented);
    }

    /// <summary>Premultiplied <paramref name="s"/> over <paramref name="d"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Over(uint s, uint d)
    {
        uint u = 256 - (s >> 24) - (s >> 31);
        return s + ((((d & 0xFF00FF) * u + 0x800080) >> 8) & 0xFF00FF) + ((((d >> 8) & 0xFF00FF) * u + 0x800080) & 0xFF00FF00);
    }

    /// <summary>The color of single points, with everything that is the same for all of them prepared.</summary>
    private readonly struct Painter
    {
        private readonly Relief _s;
        private readonly double _cx, _cy, _hw, _hh, _radius, _w, _h, _blur, _rimWidth;
        private readonly double _hcx, _hcy, _hhw, _hhh, _holeRadius;
        private readonly bool _hole, _ground;
        private readonly double _raised, _sunk, _dark, _light, _halo;
        private readonly uint _shadowColor, _lightColor, _base;

        public Painter(in Relief s, NeuPalette p)
        {
            _s = s;
            _w = s.Right - s.Left;
            _h = s.Bottom - s.Top;
            _cx = (s.Left + s.Right) / 2;
            _cy = (s.Top + s.Bottom) / 2;
            _radius = Math.Clamp(s.Radius, 0, Math.Min(_w, _h) / 2);
            _hw = _w / 2 - _radius;
            _hh = _h / 2 - _radius;
            _blur = Math.Max(0.6, 2 * s.Depth);
            _rimWidth = Math.Clamp(s.Depth * 0.18, 0.8, 1.6);
            _hole = !s.Hole.IsEmpty;
            _ground = !s.Ground.IsEmpty;
            if (_hole)
            {
                double hw = s.Hole.Width / 2.0, hh = s.Hole.Height / 2.0;
                _holeRadius = Math.Clamp(s.HoleRadius, 0, Math.Min(hw, hh));
                (_hcx, _hcy, _hhw, _hhh) = (s.Hole.Left + hw, s.Hole.Top + hh, hw - _holeRadius, hh - _holeRadius);
            }
            _raised = Math.Max(0, s.Height);
            _sunk = Math.Max(0, -s.Height);
            (_shadowColor, _dark, _lightColor, _light, _base) = (p.Shadow, p.ShadowOpacity, p.Light, p.LightOpacity, p.Base);
            _halo = s.Afloat ? _light * 0.3 : _light;
        }

        /// <summary>The premultiplied color to put over what is there.</summary>
        public uint At(double px, double py)
        {
            double r = 0, g = 0, b = 0, a = 0;
            void Put(uint c, double o)
            {
                if (o <= 0) return;
                double u = 1 - o;
                r = ((c >> 16) & 0xFF) * o + r * u;
                g = ((c >> 8) & 0xFF) * o + g * u;
                b = (c & 0xFF) * o + b * u;
                a = o + a * u;
            }

            double dx = px - _cx, dy = py - _cy, off = _s.Depth;
            double d = Distance(dx, dy, _hw, _hh, _radius), cover = Math.Clamp(0.5 - d, 0, 1);
            double dh = _hole ? Distance(px - _hcx, py - _hcy, _hhw, _hhh, _holeRadius) : 1e6;
            double open = _hole ? Math.Clamp(0.5 - dh, 0, 1) : 0, solid = cover * (1 - open);
            // Not where the shape covers it anyway: the edge of the opening would get two layers.
            if (_ground && (cover < 1 || _s.FillOpacity < 1) && px > _s.Ground.Left && px < _s.Ground.Right && py > _s.Ground.Top && py < _s.Ground.Bottom)
                Put(_base, 1 - open);

            if (_raised > 0 && cover < 1)
            {
                double outside = (1 - cover) * _raised;
                Put(_shadowColor, Soft(Distance(dx - off, dy - off, _hw, _hh, _radius), _blur) * _dark * outside);
                Put(_lightColor, Soft(Distance(dx + off, dy + off, _hw, _hh, _radius), _blur) * _halo * outside);
            }

            if (solid > 0)
            {
                Put(_s.Fill, solid * _s.FillOpacity);
                if (_s.Curve > 0)
                {
                    // Raised: light at the top left, dark at the bottom right; recessed the other way round.
                    double t = Math.Clamp((dx / _w + dy / _h) * Math.Sign(_s.Height), -1, 1) * _s.Curve * Math.Abs(_s.Height) * solid;
                    if (t < 0) Put(_lightColor, -t * _light * 0.75);
                    else Put(_shadowColor, t * _dark * 0.45);
                }
                if (_raised > 0 && _s.Rim > 0)
                {
                    double k = _rimWidth;
                    Put(_shadowColor, (1 - Soft(Distance(dx + k, dy + k, _hw, _hh, _radius), k)) * _dark * 0.35 * _s.Rim * _raised * solid);
                    Put(_lightColor, (1 - Soft(Distance(dx - k, dy - k, _hw, _hh, _radius), k)) * Math.Min(1, _light * 1.5) * _s.Rim * _raised * solid);
                }
            }
            if (_sunk > 0 && cover > 0)
            {
                double shade = _sunk * (solid + cover * open * _s.HoleShade), shine = _sunk * (solid + cover * open * _s.HoleLight);
                if (shade > 0) Put(_shadowColor, (1 - Soft(Distance(dx - off, dy - off, _hw, _hh, _radius), _blur)) * _dark * shade);
                if (shine > 0) Put(_lightColor, (1 - Soft(Distance(dx + off, dy + off, _hw, _hh, _radius), _blur)) * _light * shine);
            }
            if (_s.LineOpacity > 0 && _s.LineWidth > 0)
            {
                // Just outside of the opening (or just inside of the shape), with a faint glow to both sides.
                double at = _hole ? dh - _s.LineWidth / 2 : d + _s.LineWidth / 2;
                double line = Math.Clamp(_s.LineWidth / 2 + 0.5 - Math.Abs(at), 0, 1);
                double glow = Math.Clamp(1 - Math.Abs(at) / (3.5 * _s.LineWidth), 0, 1);
                Put(_s.Line, Math.Max(line, 0.30 * glow * glow) * _s.LineOpacity * (_hole ? 1 - open : 1));
            }
            if (a <= 0.002) return 0;
            return ((uint)(a * 255 + 0.5) << 24) | ((uint)(r + 0.5) << 16) | ((uint)(g + 0.5) << 8) | (uint)(b + 0.5);
        }
    }
}

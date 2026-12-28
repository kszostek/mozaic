using Mozaic.Core;
using Mozaic.Core.Config;
using Mozaic.Core.Neumorphism;

namespace Mozaic.Tests;

public class NeumorphismConfigTests
{
    [Fact]
    public void TheDefaultConfigKeepsTheClassicSkin()
    {
        var c = ConfigParser.Parse(DefaultConfig.Text);
        Assert.Empty(c.Errors);
        Assert.Equal("classic", c.Skin);
        // What the default config writes out is what applies without it.
        var defaults = new NeumorphismConfig();
        Assert.Equal((defaults.Theme, defaults.Background, defaults.Accent, defaults.Depth, defaults.Intensity, defaults.Radius, defaults.Bezel),
            (c.Neumorphism.Theme, c.Neumorphism.Background, c.Neumorphism.Accent, c.Neumorphism.Depth, c.Neumorphism.Intensity, c.Neumorphism.Radius, c.Neumorphism.Bezel));
        Assert.Equal((defaults.Inactive, defaults.AccentLine, defaults.Desk, defaults.Animation),
            (c.Neumorphism.Inactive, c.Neumorphism.AccentLine, c.Neumorphism.Desk, c.Neumorphism.Animation));
    }

    [Fact]
    public void AllOptionsAreRead()
    {
        var c = ConfigParser.Parse("""
            skin Neumorphism
            neumorphism {
                theme dark
                background #203040
                accent #ff8800
                depth 9px
                intensity 80%
                radius 20
                bezel 4
                inactive flat
                accent_line no
                desk no
                animation off
            }
            gaps inner 7
            """);
        Assert.Empty(c.Errors);
        var n = c.Neumorphism;
        Assert.Equal("neumorphism", c.Skin);
        Assert.Equal(("dark", 0x203040u, 0xFF8800u, 9, 80, 20, 4), (n.Theme, n.Background, n.Accent, n.Depth, n.Intensity, n.Radius, n.Bezel));
        Assert.Equal(("flat", false, false, false), (n.Inactive, n.AccentLine, n.Desk, n.Animation));
        Assert.Equal(7, c.GapsInner); // the block ended
    }

    [Theory]
    [InlineData("skin shiny")]
    [InlineData("neumorphism yes")]
    [InlineData("neumorphism {\n theme purple\n}")]
    [InlineData("neumorphism {\n inactive raised\n}")]
    [InlineData("neumorphism {\n glow 5\n}")]
    [InlineData("neumorphism {\n background blue\n}")]
    public void MistakesAreReported(string text)
    {
        var c = ConfigParser.Parse(text);
        Assert.Single(c.Errors);
        Assert.Equal("classic", c.Skin);
    }

    [Fact]
    public void SizesStayWithinLimits()
    {
        var n = ConfigParser.Parse("neumorphism {\n depth 200\n intensity 0\n radius -4\n bezel 999\n}").Neumorphism;
        Assert.Equal((16, 10, 0, 40), (n.Depth, n.Intensity, n.Radius, n.Bezel));
    }

    [Fact]
    public void TheSettingsAppCanEditIt()
    {
        var d = new ConfigDocument("# mine\ngaps inner 5\nbar {\n}\n");
        d.Set("skin", "neumorphism");
        d.Set("depth", "8", "neumorphism");
        d.Set("theme", "light", "neumorphism");
        d.Set("depth", "10", "neumorphism");
        Assert.Equal("10", d.Get("depth", "neumorphism"));
        var c = ConfigParser.Parse(d.Text);
        Assert.Empty(c.Errors);
        Assert.Equal(("neumorphism", 10, "light", 5), (c.Skin, c.Neumorphism.Depth, c.Neumorphism.Theme, c.GapsInner));
        Assert.StartsWith("# mine\ngaps inner 5\nskin neumorphism\nbar {", d.Text);
    }
}

public class NeuPaletteTests
{
    private static NeuPalette Make(string options, bool dark = false) =>
        NeuPalette.Create(ConfigParser.Parse("neumorphism {\n" + options + "\n}").Neumorphism, 0x2E9EF4, 0x900000, dark);

    [Fact]
    public void ThemeFollowsWindowsUnlessTheConfigDecides()
    {
        Assert.False(Make("theme auto").IsDark);
        Assert.True(Make("theme auto", dark: true).IsDark);
        Assert.False(Make("theme light", dark: true).IsDark);
        Assert.True(Make("theme dark").IsDark);
        Assert.True(Make("theme light\nbackground #101418").IsDark);
        Assert.Equal(0x101418u, Make("background #101418").Base);
        Assert.Equal(0x2E9EF4u, Make("").Accent);
        Assert.Equal(0xFF0000u, Make("accent #ff0000").Accent);
    }

    [Theory]
    [InlineData("#e3e8ef")]
    [InlineData("#2a2f38")]
    [InlineData("#ffffff")]
    [InlineData("#000000")]
    [InlineData("#808080")]
    [InlineData("#f2d5c4")]
    [InlineData("#5a2d82")]
    [InlineData("#2e9ef4")]
    public void EverythingCanBeReadOnEveryMaterial(string background)
    {
        var p = Make("background " + background);
        Assert.True(NeuPalette.Contrast(p.Text, p.Base) >= 5, $"text {NeuPalette.Contrast(p.Text, p.Base):0.0}");
        Assert.True(NeuPalette.Contrast(p.Dim, p.Base) >= 2.9, $"dim {NeuPalette.Contrast(p.Dim, p.Base):0.0}");
        Assert.True(NeuPalette.Contrast(p.AccentText, p.Base) >= 3.5, $"accent {NeuPalette.Contrast(p.AccentText, p.Base):0.0}");
        Assert.True(NeuPalette.Contrast(p.Text, p.Base) > NeuPalette.Contrast(p.Dim, p.Base));
        Assert.True(NeuPalette.Luminance(p.Shadow) <= NeuPalette.Luminance(p.Base));
    }

    [Fact]
    public void IntensityMakesLightAndShadowStronger()
    {
        NeuPalette soft = Make("intensity 20"), hard = Make("intensity 90");
        Assert.True(soft.ShadowOpacity < hard.ShadowOpacity);
        Assert.True(soft.LightOpacity < hard.LightOpacity);
    }
}

public class ReliefTests
{
    private static readonly NeuPalette P = NeuPalette.Create(new NeumorphismConfig { Theme = "light" }, 0x2E9EF4, 0x900000, false);
    private const int W = 300, H = 220;

    private static Relief Shape(double height) => new()
    {
        Left = 40, Top = 40, Right = 260, Bottom = 180, Radius = 16, Height = height, Depth = 6, Fill = P.Base, FillOpacity = 1,
    };

    private static uint[] Draw(Relief r, uint background = 0)
    {
        var px = new uint[W * H];
        Array.Fill(px, 0xFF000000 | (background == 0 ? P.Base : background));
        r.Draw(px, W, 0, 0, P);
        return px;
    }

    private static double Lum(uint[] px, int x, int y) => NeuPalette.Luminance(px[y * W + x] & 0xFFFFFF);

    [Fact]
    public void FlatThingsAreInvisible()
    {
        // Rounding may be off by one along the edge.
        Assert.All(Draw(Shape(0)), p =>
        {
            for (int s = 0; s < 32; s += 8) Assert.InRange((int)((p >> s) & 0xFF) - (int)(((0xFF000000 | P.Base) >> s) & 0xFF), -1, 1);
        });
    }

    [Fact]
    public void RaisedThingsAreLitFromTheTopLeft()
    {
        var px = Draw(Shape(1));
        double plain = NeuPalette.Luminance(P.Base);
        Assert.True(Lum(px, 36, 110) > plain, "light on the left");
        Assert.True(Lum(px, 150, 36) > plain, "light above");
        Assert.True(Lum(px, 264, 110) < plain - 0.05, "shadow on the right");
        Assert.True(Lum(px, 150, 184) < plain - 0.05, "shadow below");
        Assert.Equal(0xFF000000 | P.Base, px[110 * W + 150]); // the surface itself is flat
        Assert.Equal(0xFF000000 | P.Base, px[2 * W + 2]);     // and far away there is nothing
    }

    [Fact]
    public void RecessedThingsAreShadedInsideOnly()
    {
        var px = Draw(Shape(-1));
        double plain = NeuPalette.Luminance(P.Base);
        Assert.True(Lum(px, 43, 110) < plain - 0.05, "shadow at the left edge");
        Assert.True(Lum(px, 150, 43) < plain - 0.05, "shadow at the upper edge");
        Assert.True(Lum(px, 256, 110) > plain, "light at the right edge");
        Assert.True(Lum(px, 150, 176) > plain, "light at the lower edge");
        Assert.Equal(0xFF000000 | P.Base, px[110 * W + 36]);
        Assert.Equal(0xFF000000 | P.Base, px[190 * W + 150]);
    }

    [Fact]
    public void HalfRaisedIsLessThanRaised()
    {
        double plain = NeuPalette.Luminance(P.Base), half = Lum(Draw(Shape(0.5)), 264, 110), full = Lum(Draw(Shape(1)), 264, 110);
        Assert.True(plain > half && half > full);
    }

    private static readonly Relief[] s_shapes =
    {
        Shape(1) with { Rim = 1 },
        Shape(-1),
        Shape(0.4) with { Radius = 70, Curve = 0.6 },
        Shape(1) with { Left = 40.3, Right = 200.75, LineWidth = 2, LineOpacity = 0.9, Line = 0x2E9EF4 },
        Shape(1) with { Ground = new Rect(20, 25, 280, 200), Hole = new Rect(48, 70, 252, 172), HoleRadius = 9, LineWidth = 2, LineOpacity = 1, Line = 0x2E9EF4, Rim = 1 },
        Shape(-0.7) with { Ground = new Rect(20, 25, 280, 200), Hole = new Rect(48, 70, 252, 172), HoleRadius = 9, HoleShade = 0.6, HoleLight = 0.3 },
    };

    public static TheoryData<int> ShapeNumbers => new(Enumerable.Range(0, s_shapes.Length));

    /// <summary>Straight edges are calculated once and copied; that must not change a single pixel.</summary>
    [Theory]
    [MemberData(nameof(ShapeNumbers))]
    public void ShortcutsGiveTheSamePicture(int i)
    {
        var fast = Draw(s_shapes[i], 0x808080);
        var one = new uint[1];
        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++)
            {
                one[0] = 0xFF808080;
                s_shapes[i].Draw(one, 1, x, y, P); // one pixel at a time: no shortcuts
                Assert.True(one[0] == fast[y * W + x], $"({x}, {y}): {one[0]:X8} instead of {fast[y * W + x]:X8}");
            }
        }
    }

    /// <summary>Windows get their relief in four strips; they must fit together.</summary>
    [Fact]
    public void PartsFitTogether()
    {
        var whole = Draw(s_shapes[5], 0x808080);
        var parts = new[] { new Rect(0, 0, W, 90), new Rect(0, 150, W, H), new Rect(0, 90, 70, 150), new Rect(230, 90, W, 150) };
        foreach (var part in parts)
        {
            var px = new uint[part.Width * part.Height];
            Array.Fill(px, 0xFF808080);
            s_shapes[5].Draw(px, part.Width, part.Left, part.Top, P);
            for (int y = 0; y < part.Height; y++)
                for (int x = 0; x < part.Width; x++)
                    Assert.Equal(whole[(part.Top + y) * W + part.Left + x], px[y * part.Width + x]);
        }
    }

    [Fact]
    public void TheOpeningStaysClear()
    {
        // On a transparent picture, like the strips around a window.
        var px = new uint[W * H];
        s_shapes[4].Draw(px, W, 0, 0, P);
        Assert.Equal(0u, px[120 * W + 150]);
        Assert.Equal(0u, px[72 * W + 150]);
        Assert.Equal(0xFF000000 | P.Base, px[60 * W + 150]);
        Assert.Equal(255u, px[26 * W + 21] >> 24); // the ground is opaque
        Assert.Equal(0u, px[10 * W + 150]);

        // The shadow of a recess falls on the window, but only near its upper left edges.
        px = new uint[W * H];
        s_shapes[5].Draw(px, W, 0, 0, P);
        Assert.InRange(px[120 * W + 49] >> 24, 1u, 160u);
        Assert.Equal(0u, px[120 * W + 150]);
    }

    [Fact]
    public void ClippedColumnsStayUntouched()
    {
        var px = new uint[W * H];
        s_shapes[0].Draw(px, W, 0, 0, P, clipLeft: 100, clipRight: 120);
        Assert.Equal(0u, px[110 * W + 99]);
        Assert.NotEqual(0u, px[110 * W + 100]);
        Assert.NotEqual(0u, px[110 * W + 119]);
        Assert.Equal(0u, px[110 * W + 120]);
    }

    [Fact]
    public void TinyAndEmptyShapesAreFine()
    {
        var px = new uint[W * H];
        new Relief { Left = 10, Top = 10, Right = 10, Bottom = 20, Height = 1, Depth = 3, FillOpacity = 1 }.Draw(px, W, 0, 0, P);
        Assert.All(px, p => Assert.Equal(0u, p));
        new Relief { Left = 10, Top = 10, Right = 12, Bottom = 13, Radius = 50, Height = -1, Depth = 6, FillOpacity = 1, Hole = new Rect(11, 11, 12, 12), HoleRadius = 9 }.Draw(px, W, 0, 0, P);
        new Relief { Left = -500, Top = -500, Right = -100, Bottom = -100, Height = 1, Depth = 6, FillOpacity = 1 }.Draw(px, W, 0, 0, P);
        new Relief { Left = 0, Top = 0, Right = 5, Bottom = 5 }.Draw(Span<uint>.Empty, 0, 0, 0, P);
    }
}

public class PlateLayoutTests
{
    private const int Tab = 20, Bezel = 6;

    private static List<TabBarInfo> Compute(Fixture f, bool titleBars = false, int inner = 5, int outer = 10, bool smart = false) =>
        LayoutEngine.Compute(f.Tree, _ => new LayoutSettings
        {
            InnerGap = inner, OuterTop = outer, OuterBottom = outer, OuterLeft = outer, OuterRight = outer, SmartGaps = smart,
            TabHeight = Tab, TitleBars = titleBars, TitleGap = 2, BorderWidth = 3, Bezel = Bezel,
        });

    private static List<Node> Plates(Fixture f) => Tree.WindowsIn(f.Ws).Where(w => !w.PlateRect.IsEmpty).ToList();

    private static void AssertCovered(Fixture f)
    {
        // The cells cover the workspace completely and never overlap.
        var plates = Plates(f);
        var ws = f.Ws.Rect;
        Assert.Equal((long)ws.Width * ws.Height, plates.Sum(p => (long)p.PlateCell.Width * p.PlateCell.Height));
        for (int i = 0; i < plates.Count; i++)
        {
            var p = plates[i];
            Assert.Equal(p.PlateRect.Width * p.PlateRect.Height, p.PlateRect.IntersectionArea(p.PlateCell));
            Assert.Equal(p.WindowRect.Width * p.WindowRect.Height, p.WindowRect.IntersectionArea(p.PlateRect));
            Assert.Equal(p.PlateRect.Right - Bezel, p.WindowRect.Right);
            Assert.Equal(p.PlateRect.Bottom - Bezel, p.WindowRect.Bottom);
            for (int k = i + 1; k < plates.Count; k++) Assert.Equal(0, p.PlateCell.IntersectionArea(plates[k].PlateCell));
        }
    }

    [Fact]
    public void EveryWindowSitsOnAPlate()
    {
        var f = new Fixture();
        f.Open("A");
        f.Open("B");
        f.Tree.Split(Orientation.Vertical);
        f.Open("C");
        Assert.Empty(Compute(f));
        Assert.Equal(3, Plates(f).Count);
        AssertCovered(f);
        // Same places as without plates; the bezel replaces the border.
        Assert.Equal(f["A"].PlateRect.Inset(Bezel), f["A"].WindowRect);
        Assert.Equal(5, f["B"].PlateRect.Left - f["A"].PlateRect.Right);
        Assert.Equal(5 + 10, f["A"].PlateRect.Left);
        Assert.Equal(0, f["A"].PlateCell.Left);
    }

    [Fact]
    public void TitlesLieOnThePlate()
    {
        var f = new Fixture();
        f.Open("A");
        f.Open("B");
        var bars = Compute(f, titleBars: true);
        Assert.Equal(2, bars.Count);
        AssertCovered(f);
        var a = f["A"];
        var bar = bars.Single(b => b.Container == a);
        Assert.True(bar.OnPlate);
        Assert.Equal(Tab, bar.Rect.Height);
        Assert.Equal(a.PlateRect.Top + Bezel / 2, bar.Rect.Top);
        Assert.Equal((a.WindowRect.Left, a.WindowRect.Right), (bar.Rect.Left, bar.Rect.Right));
        Assert.Equal(bar.Rect.Bottom + 2, a.WindowRect.Top);
    }

    [Fact]
    public void TabsShareThePlateOfTheirWindow()
    {
        var f = new Fixture();
        f.Open("A");
        f.Open("B");
        f.Tree.Split(Orientation.Vertical);
        f.Tree.SetLayout(LayoutKind.Tabbed);
        f.Open("C");
        var bar = Assert.Single(Compute(f, titleBars: false));
        Assert.Equal("H[A T[B C]]", f.Layout);
        AssertCovered(f);
        Assert.Equal(new[] { "A", "C" }, Plates(f).Select(p => p.Title));
        Assert.True(bar.OnPlate);
        Assert.Equal(f["C"].PlateRect.Top + Bezel / 2, bar.Rect.Top);
        Assert.Equal(bar.Rect.Bottom + 2, f["C"].WindowRect.Top);
    }

    [Fact]
    public void TabsAboveSeveralWindowsStandAlone()
    {
        var f = new Fixture();
        f.Open("A");
        f.Tree.Split(Orientation.Vertical);
        f.Tree.SetLayout(LayoutKind.Tabbed);
        f.Open("B");
        f.Tree.Split(Orientation.Horizontal);
        f.Open("C");
        var bar = Assert.Single(Compute(f));
        Assert.False(bar.OnPlate);
        Assert.Equal(2, Plates(f).Count);
        Assert.All(Plates(f), p => Assert.True(p.PlateRect.Top >= bar.Rect.Bottom + 5));
    }

    [Fact]
    public void SmartGapsAndFullscreen()
    {
        var f = new Fixture();
        f.Open("A");
        Compute(f, smart: true);
        AssertCovered(f);
        Assert.Equal(f.Ws.Rect, f["A"].PlateRect);
        f["A"].Fullscreen = true;
        Compute(f);
        Assert.Equal(f.Output.OutputRect, f["A"].WindowRect);
    }

    [Fact]
    public void ClassicLayoutHasNoPlates()
    {
        var f = new Fixture();
        f.Open("A");
        Compute(f);
        Assert.Single(Plates(f));
        f.Compute(inner: 5);
        Assert.Empty(Plates(f));
    }
}

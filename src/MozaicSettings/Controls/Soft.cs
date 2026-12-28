using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mozaic.Core.Config;
using Mozaic.Core.Neumorphism;

namespace Mozaic.Settings;

/// <summary>
/// Dresses this app in the neumorphic skin while the config has it: the brushes of the Fluent theme get the colors of
/// the material, and every <see cref="SoftBorder"/> is raised or recessed.
/// </summary>
public static class Soft
{
    /// <summary>The colors of the skin, or null for the normal look; inherited by everything in a window.</summary>
    public static readonly DependencyProperty PaletteProperty = DependencyProperty.RegisterAttached("Palette", typeof(NeuPalette), typeof(Soft),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly List<string> Replaced = new();

    public static NeuPalette? Current { get; private set; }
    public static bool IsDark => Current?.IsDark ?? Native.SystemUsesDarkTheme();
    public static event Action? Changed;

    public static NeuPalette? GetPalette(DependencyObject d) => (NeuPalette?)d.GetValue(PaletteProperty);
    public static void SetPalette(DependencyObject d, NeuPalette? value) => d.SetValue(PaletteProperty, value);

    public static NeuPalette PaletteOf(MozaicConfig cfg) =>
        NeuPalette.Create(cfg.Neumorphism, cfg.Focused.Indicator, cfg.Urgent.Background, Native.SystemUsesDarkTheme());

    /// <summary>Follows the skin of the config that is being edited.</summary>
    public static void Follow(MozaicConfig cfg)
    {
        var palette = cfg.Skin == "neumorphism" ? PaletteOf(cfg) : null;
        if (palette == Current) return;
        Current = palette;
        var app = Application.Current;
        foreach (var key in Replaced) app.Resources.Remove(key);
        Replaced.Clear();
        app.ThemeMode = palette == null ? ThemeMode.System : palette.IsDark ? ThemeMode.Dark : ThemeMode.Light;
        if (palette is { } p)
        {
            uint edge = NeuPalette.Mix(p.Base, p.Shadow, 0.22);
            Put("ApplicationBackgroundBrush", Paint(p.Base));
            Put("TextFillColorPrimaryBrush", Paint(p.Text));
            Put("TextFillColorSecondaryBrush", Paint(NeuPalette.Readable(p.Dim, p.Base, 4.5)));
            Put("AccentTextFillColorPrimaryBrush", Paint(p.AccentText));
            Put("AccentFillColorDefaultBrush", Paint(p.Accent));
            Put("TextOnAccentFillColorPrimaryBrush", Paint(NeuPalette.Contrast(0xFFFFFF, p.Accent) >= 2.6 ? 0xFFFFFFu : 0x10151Du));
            foreach (var part in new[] { "SliderThumbBackground", "SliderThumbBackgroundPointerOver", "AccentButtonBackground", "AccentButtonBorderBrush" }) Put(part, Paint(p.Accent));
            foreach (var part in new[] { "AccentButtonBackgroundPointerOver", "AccentButtonBackgroundPressed" }) Put(part, Paint(NeuPalette.Mix(p.Accent, p.Base, 0.15)));
            foreach (var part in new[] { "SliderTrackFill", "SliderTrackFillPointerOver" }) Put(part, Paint(NeuPalette.Mix(p.Base, p.Shadow, 0.45)));
            Put("SliderOuterThumbBackground", Paint(NeuPalette.Mix(p.Base, p.Light, p.LightOpacity)));
            Put("CardBackgroundFillColorDefaultBrush", Paint(p.Base));
            Put("CardStrokeColorDefaultBrush", Paint(edge));
            Put("DividerStrokeColorDefaultBrush", Paint(edge));
            Put("SubtleFillColorSecondaryBrush", Paint(p.Floor));
            // Room for the light and the shadow of the cards.
            Put("CardMargin", new Thickness(0, 0, 0, 13));
        }
        foreach (Window w in app.Windows) Dress(w);
        Changed?.Invoke();

        void Put(string key, object value)
        {
            app.Resources[key] = value;
            Replaced.Add(key);
        }
        static Brush Paint(uint rgb)
        {
            var b = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            b.Freeze();
            return b;
        }
    }

    /// <summary>For windows that open later.</summary>
    public static void Dress(Window w)
    {
        SetPalette(w, Current);
        if (Current != null) w.SetResourceReference(Control.BackgroundProperty, "ApplicationBackgroundBrush");
        else w.ClearValue(Control.BackgroundProperty);
    }

    /// <summary>A picture made of 0xAARRGGBB pixels (premultiplied).</summary>
    public static BitmapSource Picture(uint[] pixels, int width, int height, double pixelsPerDip)
    {
        var bmp = BitmapSource.Create(width, height, 96 * pixelsPerDip, 96 * pixelsPerDip, PixelFormats.Pbgra32, null, pixels, width * 4);
        bmp.Freeze();
        return bmp;
    }
}

public enum SoftShape
{
    None,
    Raised,
    Recessed,
}

/// <summary>A border that is pressed out of the material, or into it, while the neumorphic skin is on.</summary>
public class SoftBorder : Border
{
    public static readonly DependencyProperty ShapeProperty = DependencyProperty.Register(nameof(Shape), typeof(SoftShape), typeof(SoftBorder),
        new FrameworkPropertyMetadata(SoftShape.Raised, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty DepthProperty = DependencyProperty.Register(nameof(Depth), typeof(double), typeof(SoftBorder),
        new FrameworkPropertyMetadata(3.5, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Made of the accent color instead of the material.</summary>
    public static readonly DependencyProperty LitProperty = DependencyProperty.Register(nameof(Lit), typeof(bool), typeof(SoftBorder),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public bool Lit { get => (bool)GetValue(LitProperty); set => SetValue(LitProperty, value); }
    public SoftShape Shape { get => (SoftShape)GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }
    public double Depth { get => (double)GetValue(DepthProperty); set => SetValue(DepthProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        if (Soft.GetPalette(this) is not { } p)
        {
            base.OnRender(dc);
            return;
        }
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); // takes clicks everywhere
        double k = VisualTreeHelper.GetDpi(this).PixelsPerDip, depth = Depth * k;
        int w = (int)Math.Round(ActualWidth * k), h = (int)Math.Round(ActualHeight * k);
        if (Shape == SoftShape.None || w < 3 || h < 3) return;
        // The light and the shadow of raised things lie outside of them.
        int room = Shape == SoftShape.Raised ? (int)Math.Ceiling(Relief.Reach(depth)) + 1 : 1, fullW = w + 2 * room, fullH = h + 2 * room;
        var px = new uint[fullW * fullH];
        double radius = CornerRadius.TopLeft * (CornerRadius.TopLeft < 10 ? 1.5 : 1) * k;
        Relief.Shape(room, room, room + w, room + h, radius, Shape == SoftShape.Raised ? 1 : -1, depth, p, Lit ? p.Accent : null).Draw(px, fullW, 0, 0, p);
        dc.DrawImage(Soft.Picture(px, fullW, fullH, k), new Rect(-room / k, -room / k, fullW / k, fullH / k));
    }
}

using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Mozaic.Core;
using Mozaic.Core.Neumorphism;
using Box = Mozaic.Core.Rect;
using Rect = System.Windows.Rect;

namespace Mozaic.Settings;

/// <summary>
/// The preview of the neumorphic skin. Windows and bars are laid out and shaded by the code Mozaic itself uses, so
/// every option looks here like on the screen, only smaller.
/// </summary>
public sealed partial class LayoutPreview
{
    private void RenderSoft(DrawingContext dc, SettingsModel m)
    {
        var cfg = m.Parsed;
        var n = cfg.Neumorphism;
        double fullH = ActualHeight, fullW = Math.Min(ActualWidth, fullH * 16 / 9), ox = (ActualWidth - fullW) / 2;
        double k = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        int w = (int)(fullW * k), h = (int)(fullH * k);
        if (w < 80 || h < 60) return;
        double s = w / 1280.0; // a part of the desktop, large enough to see the shadows
        int S(double v) => (int)Math.Round(v * s);
        var p = Soft.PaletteOf(cfg);
        uint solid = 0xFF000000;
        var px = new uint[w * h];
        for (int y = 0; y < h; y++)
            new Span<uint>(px, y * w, w).Fill(solid | (n.Desk ? p.Base : NeuPalette.Mix(0x1F3B5C, 0x4C2A5E, y / (double)h)));
        var texts = new List<(string Text, double X, double Y, double Size, uint Color, bool Center, bool Bold)>();

        void Shape(Box r, double radius, double height, double depth, uint? fill = null) =>
            Relief.Shape(r.Left, r.Top, r.Right, r.Bottom, radius, height, depth, p, fill).Draw(px, w, 0, 0, p);
        void Fill(Box r, uint rgb)
        {
            for (int y = Math.Max(0, r.Top); y < Math.Min(h, r.Bottom); y++)
                for (int x = Math.Max(0, r.Left); x < Math.Min(w, r.Right); x++) px[y * w + x] = solid | rgb;
        }

        // The bar
        var area = new Box(0, 0, w, h);
        double small = Math.Min(n.Depth, 5) * 0.6 * s;
        if (m.BarVisible && cfg.Bar is { } bar)
        {
            int bh = S(bar.Height > 0 ? bar.Height + 8 : 38);
            bool bottom = bar.Position == "bottom";
            var br = bottom ? new Box(0, h - bh, w, h) : new Box(0, 0, w, bh);
            Fill(br, p.Base);
            int inset = S(5), size = bh - 2 * inset, x = S(8);
            for (int i = 0; i < 3; i++)
            {
                Shape(Box.FromSize(x, br.Top + inset, S(34), size), S(8), i == 0 ? 1 : -1, small);
                texts.Add(((i + 1).ToString(CultureInfo.InvariantCulture), x + S(34) / 2.0, br.CenterY, 13 * s, i == 0 ? p.AccentText : p.Dim, true, i == 0));
                x += S(34 + 8);
            }
            texts.Add(("12:34", w - S(40), br.CenterY, 13 * s, p.Text, true, false));
            area = bottom ? new Box(0, 0, w, h - bh) : new Box(0, bh, w, h);
        }

        // The dock
        if (cfg.Dock.Enabled)
        {
            int height = S(62), tile = S(38), step = S(48), width = step * 5 + S(22), bottom = h - S(Math.Max(6, cfg.Dock.Margin));
            var panel = Box.FromSize((w - width) / 2, bottom - height, width, height);
            double radius = Math.Min(n.Radius + 4, 30) * s, depth = Math.Min(n.Depth, 7) * s;
            Shape(panel, radius, 1, depth);
            Shape(panel.Inset(S(4)), radius - S(4), -1, depth * 0.7);
            uint[] colors = { p.Accent, 0xF59E0B, 0x22C55E, 0x8B5CF6, 0xEF4444 };
            for (int i = 0; i < colors.Length; i++)
            {
                int cx = panel.Left + S(11) + step * i + step / 2, half = tile / 2;
                if (i == 1) Shape(new Box(cx - half - S(3), panel.Top + S(8), cx + half + S(3), panel.Bottom - S(8)), Math.Max(S(4), radius - S(9)), 1, 3 * s);
                Shape(Box.FromSize(cx - S(14), panel.CenterY - S(16), S(28), S(28)), S(7), 0, 0, colors[i]);
                if (i is 1 or 2) Fill(Box.FromSize(cx - (i == 1 ? S(8) : S(3)), panel.Bottom - S(12), i == 1 ? S(16) : S(6), Math.Max(1, S(3))), i == 1 ? p.Accent : p.Dim);
            }
            area = new Box(area.Left, area.Top, area.Right, Math.Min(area.Bottom, panel.Top));
        }

        // One window on the left, two on the right, laid out by the real layout engine.
        var tree = new Tree();
        var output = tree.AddOutput("preview", new Box(0, 0, w, h), area, primary: true);
        var ws = tree.EnsureWorkspace(output, "1");
        ws.Layout = LayoutKind.SplitH;
        var windows = new Node[3];
        for (int i = 0; i < windows.Length; i++) windows[i] = new Node(NodeKind.Window) { Title = L.T("Window") + " " + (i + 1) };
        tree.AddWindow(windows[0], ws, floating: false);
        tree.AddWindow(windows[1], ws, floating: false);
        tree.Focus(windows[1]);
        tree.Split(Orientation.Vertical, windows[1]);
        tree.AddWindow(windows[2], ws, floating: false);
        tree.Focus(windows[0]);
        int title = S(30);
        var titles = LayoutEngine.Compute(tree, _ => new LayoutSettings
        {
            InnerGap = S(cfg.GapsInner), OuterLeft = S(cfg.GapsLeft), OuterTop = S(cfg.GapsTop), OuterRight = S(cfg.GapsRight), OuterBottom = S(cfg.GapsBottom),
            TabHeight = title, TitleBars = cfg.TitleBars, TitleGap = S(4), Bezel = S(n.Bezel),
        });

        int corner = m.CornerStyle switch { "square" => 0, "small" => 4, _ => 8 };
        double opening = Math.Max(corner, n.Radius - n.Bezel) * s;
        foreach (var win in windows)
        {
            var r = win.WindowRect;
            Fill(r, 0xF9FAFB);
            for (int l = 0; l < 6; l++)
            {
                var line = Box.FromSize(r.Left + S(20), r.Top + S(24 + l * 24), (int)((r.Width - S(40)) * (l % 3 == 2 ? 0.45 : 0.85)), Math.Max(1, S(8)));
                if (line.Bottom < r.Bottom - S(14)) Fill(line, 0xDDE1E7);
            }
        }
        foreach (var win in windows.Reverse()) // the active one last: its shadow falls on the others
        {
            bool active = win == windows[0];
            double height = active ? 1 : n.Inactive == "recessed" ? -1 : 0;
            Relief.Plate(win.PlateRect, n.Desk ? win.PlateCell : default, win.WindowRect, n.Radius * s, opening, height, n.Depth * s,
                p.Accent, Math.Max(1.2, 2 * s), active && n.AccentLine ? 0.95 : 0, p).Draw(px, w, 0, 0, p);
        }
        foreach (var t in titles)
        {
            bool active = t.Container == windows[0];
            double x = t.Rect.Left + S(4);
            if (cfg.TitleBarIcons)
            {
                Shape(Box.FromSize((int)x, t.Rect.CenterY - S(8), S(16), S(16)), S(4), 0, 0, active ? p.Accent : t.Container == windows[1] ? 0xF59E0Bu : 0x22C55Eu);
                x += S(24);
            }
            texts.Add((t.Container.Title, x, t.Rect.CenterY, 13 * s, active ? p.Text : p.Dim, false, active));
            int size = S(18), right = t.Rect.Right - S(2);
            for (int i = 0; i < cfg.TitleBarButtons.Count && right - size > x + S(90); i++, right -= size + S(7))
                if (active) Shape(new Box(right - size, t.Rect.CenterY - size / 2, right, t.Rect.CenterY - size / 2 + size), size * 0.35, 0.8, small);
        }

        var screen = new Rect(ox, 0, w / k, h / k);
        dc.PushClip(new RectangleGeometry(screen, 8, 8));
        dc.DrawImage(Soft.Picture(px, w, h, k), screen);
        foreach (var (text, x, y, size, color, center, bold) in texts)
        {
            var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
                Math.Max(6, size / k), B(color), k);
            dc.DrawText(ft, new Point(ox + x / k - (center ? ft.Width / 2 : 0), y / k - ft.Height / 2));
        }
        dc.Pop();
    }
}

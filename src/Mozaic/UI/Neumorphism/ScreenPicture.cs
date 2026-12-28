using Mozaic.Core;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>
/// Puts together what the windows of Mozaic show on one monitor, in their real order: for the tests, which run on
/// a desktop that is never on the screen. The windows of other programs are only drawn as stand-ins.
/// </summary>
internal static unsafe class ScreenPicture
{
    public static void Write(string file, Node output, IReadOnlyDictionary<IntPtr, ManagedWindow> windows, bool dark)
    {
        var area = output.OutputRect;
        var px = new uint[area.Width * area.Height];
        // Stands for the wallpaper.
        for (int y = 0; y < area.Height; y++)
            new Span<uint>(px, y * area.Width, area.Width).Fill(0xFF000000 | GraphRenderer.Mix(0x35507A, 0x6A4A78, y / (double)area.Height));

        var order = WindowQuery.TopLevelWindows();
        for (int i = order.Count - 1; i >= 0; i--)
        {
            var h = order[i];
            if (!User32.IsWindowVisible(h)) continue;
            if (Win32Window.Find(h) is { } own)
            {
                if (own.Picture is { } p)
                {
                    Overlay(p.Pixels, p.X, p.Y, opaque: false);
                    continue;
                }
                if (!User32.GetWindowRect(h, out var r)) continue;
                using var s = new LayeredSurface();
                s.Resize(r.Right - r.Left, r.Bottom - r.Top);
                s.Clear();
                own.PaintTo(s);
                Gdi32.GdiFlush();
                Overlay(s, r.Left, r.Top, opaque: true);
            }
            else if (windows.ContainsKey(h))
            {
                var r = WindowQuery.FrameRect(h);
                using var s = new LayeredSurface();
                s.Resize(r.Width, r.Height);
                using (var c = Canvas.Direct(s.Hdc, r.Width, r.Height))
                {
                    c.Fill(new Rect(0, 0, r.Width, r.Height), dark ? 0x1E2025u : 0xFBFBFCu);
                    c.Fill(new Rect(0, 0, r.Width, 34), dark ? 0x2A2D33u : 0xEEF0F3u);
                    for (int l = 0; l < 7; l++)
                        c.Fill(Rect.FromSize(24, 62 + l * 30, (int)((r.Width - 48) * (l % 3 == 2 ? 0.45 : 0.85)), 9), dark ? 0x3A3E46u : 0xDDE1E7u);
                }
                Gdi32.GdiFlush();
                Overlay(s, r.Left, r.Top, opaque: true);
            }
        }
        DockPicture.WritePng(file, area.Width, area.Height, px);

        void Overlay(LayeredSurface s, int left, int top, bool opaque)
        {
            for (int y = Math.Max(0, area.Top - top); y < s.Height && top + y < area.Bottom; y++)
            {
                for (int x = Math.Max(0, area.Left - left); x < s.Width && left + x < area.Right; x++)
                {
                    uint c = s.Bits[y * s.Width + x];
                    ref uint d = ref px[(top + y - area.Top) * area.Width + left + x - area.Left];
                    d = opaque ? 0xFF000000 | c : PixelImage.Over(c, d);
                }
            }
        }
    }
}

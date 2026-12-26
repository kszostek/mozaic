using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Mozaic.Settings;

/// <summary>Icons of programs, shortcuts and Store apps (shell:AppsFolder\…), as Explorer shows them.</summary>
internal static class ShellIcon
{
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(Size size, int flags, out IntPtr bitmap);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Size { public int Width, Height; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bitmap { public int Type, Width, Height, WidthBytes; public ushort Planes, BitsPixel; public IntPtr Bits; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, in Guid iid, out IShellItemImageFactory item);
    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] private static extern int GetObject(IntPtr h, int size, out Bitmap bitmap);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);

    private static readonly Dictionary<string, ImageSource?> s_cache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? Get(string target)
    {
        if (s_cache.TryGetValue(target, out var known)) return known;
        ImageSource? image = null;
        try { image = Load(target, 48); }
        catch (Exception e) when (e is COMException or IOException or ArgumentException or InvalidCastException) { }
        return s_cache[target] = image;
    }

    private static BitmapSource? Load(string target, int size)
    {
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(target, 0, iid, out var factory) < 0) return null;
        try
        {
            const int iconOnly = 4;
            if (factory.GetImage(new Size { Width = size, Height = size }, iconOnly, out var hbm) < 0) return null;
            try
            {
                if (GetObject(hbm, Marshal.SizeOf<Bitmap>(), out var bm) == 0 || bm.Bits == 0 || bm.BitsPixel != 32) return null;
                // Rows are stored bottom up; the pixels are premultiplied.
                var pixels = new byte[bm.WidthBytes * bm.Height];
                for (int y = 0; y < bm.Height; y++)
                    Marshal.Copy(bm.Bits + (bm.Height - 1 - y) * bm.WidthBytes, pixels, y * bm.WidthBytes, bm.WidthBytes);
                var source = BitmapSource.Create(bm.Width, bm.Height, 96, 96, PixelFormats.Pbgra32, null, pixels, bm.WidthBytes);
                source.Freeze();
                return source;
            }
            finally
            {
                DeleteObject(hbm);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }
}

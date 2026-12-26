using System.Runtime.InteropServices;

namespace Mozaic.Native;

#pragma warning disable SYSLIB1054, CA1401, IDE1006

[StructLayout(LayoutKind.Sequential)]
internal struct BITMAP
{
    public int bmType, bmWidth, bmHeight, bmWidthBytes;
    public ushort bmPlanes, bmBitsPixel;
    public IntPtr bmBits;
}

[StructLayout(LayoutKind.Sequential)]
internal struct COPYDATASTRUCT
{
    public IntPtr dwData;
    public uint cbData;
    public IntPtr lpData;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PROPERTYKEY
{
    public Guid Format;
    public uint Id;

    public static readonly PROPERTYKEY AppUserModelId = new() { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
    public static readonly PROPERTYKEY LinkTarget = new() { Format = new Guid("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), Id = 2 };
}

[StructLayout(LayoutKind.Sequential)]
internal struct SHELLEXECUTEINFOW
{
    public uint cbSize;
    public uint fMask;
    public IntPtr hwnd;
    public IntPtr lpVerb;
    public IntPtr lpFile;
    public IntPtr lpParameters;
    public IntPtr lpDirectory;
    public int nShow;
    public IntPtr hInstApp;
    public IntPtr lpIDList;
    public IntPtr lpClass;
    public IntPtr hkeyClass;
    public uint dwHotKey;
    public IntPtr hIcon;
    public IntPtr hProcess;
}

/// <summary>Helpers for calling COM objects through their vtables (works with NativeAOT, no marshalling).</summary>
internal static unsafe class Com
{
    public static IntPtr Method(IntPtr obj, int index) => (*(IntPtr**)obj)[index];

    public static void Release(ref IntPtr p)
    {
        if (p == 0) return;
        ((delegate* unmanaged<IntPtr, uint>)Method(p, 2))(p);
        p = 0;
    }

    public static IntPtr Create(string clsid, string iid)
    {
        Guid c = new(clsid), i = new(iid);
        return Ole32.CoCreateInstance(&c, 0, Ole32.CLSCTX_ALL, &i, out var p) >= 0 ? p : 0;
    }

    /// <summary>Takes over a CoTaskMem string.</summary>
    public static string? TakeString(IntPtr s)
    {
        if (s == 0) return null;
        var text = Marshal.PtrToStringUni(s);
        Marshal.FreeCoTaskMem(s);
        return text;
    }
}

internal static unsafe partial class Shell32
{
    public const uint SEE_MASK_NOCLOSEPROCESS = 0x40, SEE_MASK_NOASYNC = 0x100, SEE_MASK_FLAG_NO_UI = 0x400;

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int SHCreateItemFromParsingName(string name, IntPtr bindContext, Guid* iid, out IntPtr item);

    [LibraryImport("shell32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShellExecuteExW(SHELLEXECUTEINFOW* info);
}

internal static unsafe partial class User32
{
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    public static partial IntPtr FindWindowW(string className, string? title);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    public static partial IntPtr FindWindowExW(IntPtr parent, IntPtr after, string className, string? title);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SendNotifyMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetIconInfo(IntPtr icon, ICONINFO* info);

    [LibraryImport(Dll)]
    public static partial int GetMenuItemCount(IntPtr menu);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SystemParametersInfoW(uint action, uint param, char* value, uint flags);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetPropW(IntPtr hwnd, string name, IntPtr value);
}

internal static unsafe partial class Gdi32
{
    [LibraryImport(Dll)]
    public static partial int GetObjectW(IntPtr obj, int size, void* data);

    [LibraryImport(Dll)]
    public static partial int GetDIBits(IntPtr hdc, IntPtr bitmap, uint start, uint lines, void* bits, BITMAPINFOHEADER* info, uint usage);
}

internal static unsafe partial class Dwm
{
    /// <summary>Waits until the desktop has been composed once (the next screen refresh).</summary>
    [LibraryImport("dwmapi.dll")]
    public static partial int DwmFlush();
}

/// <summary>The flat GDI+ API, used only to decode the wallpaper.</summary>
internal static unsafe partial class GdiPlus
{
    private const string Dll = "gdiplus.dll";
    public const int Format32bppPArgb = 0x000E200B, InterpolationHighQualityBilinear = 6, UnitPixel = 2;

    [StructLayout(LayoutKind.Sequential)]
    public struct StartupInput
    {
        public uint Version;
        public IntPtr DebugCallback;
        public int SuppressBackgroundThread, SuppressExternalCodecs;
    }

    [LibraryImport(Dll)] public static partial int GdiplusStartup(out IntPtr token, StartupInput* input, IntPtr output);
    [LibraryImport(Dll)] public static partial void GdiplusShutdown(IntPtr token);
    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)] public static partial int GdipCreateBitmapFromFile(string file, out IntPtr bitmap);
    [LibraryImport(Dll)] public static partial int GdipCreateBitmapFromScan0(int w, int h, int stride, int format, void* scan0, out IntPtr bitmap);
    [LibraryImport(Dll)] public static partial int GdipGetImageWidth(IntPtr image, out uint width);
    [LibraryImport(Dll)] public static partial int GdipGetImageHeight(IntPtr image, out uint height);
    [LibraryImport(Dll)] public static partial int GdipGetImageGraphicsContext(IntPtr image, out IntPtr graphics);
    [LibraryImport(Dll)] public static partial int GdipSetInterpolationMode(IntPtr graphics, int mode);
    [LibraryImport(Dll)]
    public static partial int GdipDrawImageRectRect(IntPtr graphics, IntPtr image, float dx, float dy, float dw, float dh,
        float sx, float sy, float sw, float sh, int unit, IntPtr attributes, IntPtr callback, IntPtr data);
    [LibraryImport(Dll)] public static partial int GdipDeleteGraphics(IntPtr graphics);
    [LibraryImport(Dll)] public static partial int GdipDisposeImage(IntPtr image);
}

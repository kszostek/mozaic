using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Mozaic.Native;

namespace Mozaic.Platform;

/// <summary>What a pinned program or a window's program is: name, icon, and what identifies it.</summary>
/// <param name="Target">Shortcut, executable or shell:AppsFolder\id that starts it.</param>
/// <param name="AppId">Application user model id: windows and shortcuts with the same one belong together.</param>
/// <param name="ExePath">Executable, when known.</param>
internal sealed record AppInfo(string Target, string Name, string? AppId, string? ExePath, PixelImage? Icon);

/// <summary>
/// Asks the Windows shell about programs: large icons, application ids of windows and shortcuts, the taskbar's
/// pins. Loading an icon can take a while, so all of it happens on one background (COM) thread.
/// </summary>
internal static unsafe class ShellApps
{
    private const int IconPixels = 256;
    private const string IidShellItem2 = "7E9FB0D3-919F-4307-AB2E-9B1860310C93", IidImageFactory = "BCC18B79-BA16-442F-80C4-8A59C30C463B";

    private static readonly BlockingCollection<Action> s_work = new();
    private static Thread? s_thread;
    private static IntPtr s_resolver;

    public static void Post(Action work)
    {
        if (s_thread == null)
        {
            s_thread = new Thread(Run) { IsBackground = true, Name = "shell apps", Priority = ThreadPriority.BelowNormal };
            s_thread.SetApartmentState(ApartmentState.STA);
            s_thread.Start();
        }
        s_work.Add(work);
    }

    private static void Run()
    {
        const uint apartmentThreaded = 2;
        Ole32.CoInitializeEx(0, apartmentThreaded);
        // Explorer's own "which application is this window" logic (also knows ids set at run time).
        s_resolver = Com.Create("660B90C8-73A9-4B58-8CAE-355B7F55341B", "DE25675A-72DE-44B4-9373-05170450C140");
        if (s_resolver == 0) Log.Debug("the application resolver is not available");
        foreach (var work in s_work.GetConsumingEnumerable())
        {
            try { work(); }
            catch (Exception e) { Log.Error("shell apps", e); }
        }
    }

    /// <summary>Describes a program by its shortcut, executable or shell:AppsFolder path. Null when it doesn't exist.</summary>
    public static AppInfo? Describe(string target, string? name = null)
    {
        var iid = new Guid(IidShellItem2);
        if (Shell32.SHCreateItemFromParsingName(target, 0, &iid, out var item) < 0 || item == 0) return null;
        try
        {
            string? appId = GetString(item, PROPERTYKEY.AppUserModelId);
            string? exe = null;
            if (target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                exe = GetString(item, PROPERTYKEY.LinkTarget);
                appId ??= AppIdOfShortcut(item);
            }
            else if (target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                exe = target;
            }
            if (string.IsNullOrEmpty(name))
            {
                name = DisplayName(item);
                foreach (var ext in new[] { ".lnk", ".exe" })
                    if (name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) name = name[..^4];
            }
            return new AppInfo(target, name, appId, exe, Icon(item));
        }
        finally
        {
            Com.Release(ref item);
        }
    }

    /// <summary>The program a window belongs to. Falls back to the window's own icon.</summary>
    public static AppInfo DescribeWindow(IntPtr hwnd, string className)
    {
        uint pid = WindowQuery.Pid(hwnd);
        string exe = ProcessPath(pid);
        string? appId = AppIdOfWindow(hwnd);
        AppInfo? info = null;
        // Store apps: the package's own (large) icon. A desktop program: its executable's.
        bool packaged = appId != null && appId.Contains('!');
        if (packaged) info = Describe(TaskbarPins.AppsFolder + appId);
        if (info == null && exe.Length > 0 && !(packaged && className == "ApplicationFrameWindow")) info = Describe(exe, ProgramName(exe));
        var icon = info?.Icon ?? PixelImage.FromIcon(WindowIcon(hwnd));
        string name = info?.Name ?? (exe.Length > 0 ? ProgramName(exe) : "");
        string target = info?.Target ?? exe;
        return new AppInfo(target, name, appId, exe.Length > 0 ? exe : null, icon);
    }

    /// <summary>"Notepad++ : a free (GNU) source code editor" would be a poor label: the product name, else the file name.</summary>
    private static string ProgramName(string exe)
    {
        try
        {
            var v = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
            foreach (var s in new[] { v.FileDescription, v.ProductName })
                if (!string.IsNullOrWhiteSpace(s) && s.Length <= 40) return s.Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        return Path.GetFileNameWithoutExtension(exe);
    }

    private static string ProcessPath(uint pid)
    {
        var h = Kernel32.OpenProcess(C.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == 0) return "";
        var buf = stackalloc char[1024];
        uint size = 1024;
        bool ok = Kernel32.QueryFullProcessImageNameW(h, 0, buf, ref size);
        Kernel32.CloseHandle(h);
        return ok ? new string(buf, 0, (int)size) : "";
    }

    private static IntPtr WindowIcon(IntPtr hwnd)
    {
        const uint getIcon = 0x007F;
        const int hIcon = -14, hIconSmall = -34;
        foreach (int kind in new[] { 1, 2, 0 }) // big, small2, small
            if (User32.SendMessageTimeoutW(hwnd, getIcon, kind, 0, C.SMTO_ABORTIFHUNG, 100, out var r) != 0 && r != 0) return r;
        var cls = User32.GetClassLongPtrW(hwnd, hIcon);
        return cls != 0 ? cls : User32.GetClassLongPtrW(hwnd, hIconSmall);
    }

    /// <summary>IApplicationResolver::GetAppIDForWindow.</summary>
    private static string? AppIdOfWindow(IntPtr hwnd)
    {
        if (s_resolver == 0) return null;
        IntPtr id = 0;
        int a = 0, b = 0, c = 0;
        int hr = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int*, int*, int*, int>)Com.Method(s_resolver, 5))(s_resolver, hwnd, &id, &a, &b, &c);
        return hr >= 0 ? Com.TakeString(id) : null;
    }

    /// <summary>IApplicationResolver::GetAppIDForShortcut.</summary>
    private static string? AppIdOfShortcut(IntPtr item)
    {
        if (s_resolver == 0) return null;
        IntPtr id = 0;
        int hr = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int>)Com.Method(s_resolver, 3))(s_resolver, item, &id);
        return hr >= 0 ? Com.TakeString(id) : null;
    }

    private static string? GetString(IntPtr item2, PROPERTYKEY key)
    {
        IntPtr s = 0;
        // IShellItem2::GetString
        int hr = ((delegate* unmanaged<IntPtr, PROPERTYKEY*, IntPtr*, int>)Com.Method(item2, 17))(item2, &key, &s);
        var text = hr >= 0 ? Com.TakeString(s) : null;
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static string DisplayName(IntPtr item)
    {
        IntPtr s = 0;
        // IShellItem::GetDisplayName(SIGDN_NORMALDISPLAY)
        int hr = ((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)Com.Method(item, 5))(item, 0, &s);
        return hr >= 0 ? Com.TakeString(s) ?? "" : "";
    }

    private static PixelImage? Icon(IntPtr item)
    {
        var iid = new Guid(IidImageFactory);
        IntPtr factory = 0;
        if (((delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)Com.Method(item, 0))(item, &iid, &factory) < 0 || factory == 0) return null;
        const int biggerSizeOk = 1, iconOnly = 4;
        IntPtr bitmap = 0;
        // IShellItemImageFactory::GetImage
        int hr = ((delegate* unmanaged<IntPtr, SIZE, int, IntPtr*, int>)Com.Method(factory, 3))(
            factory, new SIZE { cx = IconPixels, cy = IconPixels }, biggerSizeOk | iconOnly, &bitmap);
        Com.Release(ref factory);
        if (hr < 0 || bitmap == 0) return null;
        try { return PixelImage.FromBitmap(bitmap); }
        finally { Gdi32.DeleteObject(bitmap); }
    }

    /// <summary>Starts a program like a click in Explorer does. Returns its process id (0 when there is none).</summary>
    public static uint Launch(string target)
    {
        fixed (char* file = target)
        fixed (char* home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
        {
            var info = new SHELLEXECUTEINFOW
            {
                cbSize = (uint)sizeof(SHELLEXECUTEINFOW),
                fMask = Shell32.SEE_MASK_NOCLOSEPROCESS | Shell32.SEE_MASK_NOASYNC,
                lpFile = (IntPtr)file,
                // A shortcut has its own working directory; Windows ignores this one then.
                lpDirectory = target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? (IntPtr)home : 0,
                nShow = C.SW_SHOWNORMAL,
            };
            if (!Shell32.ShellExecuteExW(&info))
            {
                Log.Warn($"could not start {target}: error {Marshal.GetLastPInvokeError()}");
                return 0;
            }
            if (info.hProcess == 0) return 0;
            uint pid = Kernel32.GetProcessId(info.hProcess);
            Kernel32.CloseHandle(info.hProcess);
            return pid;
        }
    }
}

using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Mozaic;

/// <summary>
/// The programs pinned to the Windows taskbar, in their order: shortcuts of desktop programs and Store apps.
/// Explorer keeps the list as shell item ids in the registry (one flag byte, the length, the id list; 0xFF ends it).
/// </summary>
internal static unsafe class TaskbarPins
{
    /// <param name="Target">Path of the shortcut, or shell:AppsFolder\&lt;app id&gt; for a Store app.</param>
    public sealed record Pin(string Name, string Target);

    public const string AppsFolder = "shell:AppsFolder\\";

    private const string TaskbandKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband";
    private const uint SigdnNormalDisplay = 0, SigdnFileSysPath = 0x80058000;

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHCreateItemFromIDList(byte* pidl, Guid* iid, IntPtr* item);

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern void CoTaskMemFree(IntPtr p);

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid Format;
        public uint Id;
    }

    /// <summary>Call on a thread where COM is initialized.</summary>
    public static List<Pin> Read()
    {
        var pins = new List<Pin>();
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(TaskbandKey);
            if (key?.GetValue("Favorites") is byte[] blob)
                foreach (var (start, length) in Split(blob))
                    fixed (byte* p = blob)
                        if (IsIdList(p + start, length) && FromIdList(p + start) is { } pin && !pins.Any(x => x.Target == pin.Target))
                            pins.Add(pin);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // fall back to the shortcuts below
        }
        return pins.Count > 0 ? pins : FromFolder();
    }

    /// <summary>The id lists inside the registry value, as (offset, length).</summary>
    internal static List<(int Start, int Length)> Split(byte[] blob)
    {
        var list = new List<(int, int)>();
        int pos = 0;
        while (pos + 5 < blob.Length && blob[pos] != 0xFF)
        {
            int length = BitConverter.ToInt32(blob, pos + 1);
            if (length <= 0 || length > blob.Length - pos - 5) break;
            list.Add((pos + 5, length));
            pos += 5 + length;
        }
        return list;
    }

    /// <summary>Item ids must chain up to a terminating empty one inside the buffer; anything else is not passed on.</summary>
    private static bool IsIdList(byte* p, int length)
    {
        int pos = 0;
        while (pos + 2 <= length)
        {
            int cb = *(ushort*)(p + pos);
            if (cb == 0) return pos > 0;
            if (cb < 2) return false;
            pos += cb;
        }
        return false;
    }

    private static Pin? FromIdList(byte* pidl)
    {
        var iid = new Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93"); // IShellItem2
        IntPtr created = 0;
        if (SHCreateItemFromIDList(pidl, &iid, &created) < 0 || created == 0) return null;
        IntPtr item = created;
        try
        {
            var vtbl = *(IntPtr**)item;
            string? DisplayName(uint kind)
            {
                IntPtr s = 0;
                if (((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)vtbl[5])(item, kind, &s) < 0) return null;
                var text = Marshal.PtrToStringUni(s);
                CoTaskMemFree(s);
                return text;
            }
            var name = DisplayName(SigdnNormalDisplay) ?? "";
            if (name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
            var path = DisplayName(SigdnFileSysPath);
            if (!string.IsNullOrEmpty(path)) return File.Exists(path) ? new Pin(name, path) : null;
            // A Store app: its application id.
            var appId = new PropertyKey { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
            IntPtr value = 0;
            if (((delegate* unmanaged<IntPtr, PropertyKey*, IntPtr*, int>)vtbl[17])(item, &appId, &value) < 0 || value == 0) return null;
            var id = Marshal.PtrToStringUni(value);
            CoTaskMemFree(value);
            return string.IsNullOrEmpty(id) ? null : new Pin(name, AppsFolder + id);
        }
        finally
        {
            ((delegate* unmanaged<IntPtr, uint>)(*(IntPtr**)item)[2])(item);
        }
    }

    private static List<Pin> FromFolder()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        if (!Directory.Exists(dir)) return new List<Pin>();
        return Directory.GetFiles(dir, "*.lnk").OrderBy(File.GetCreationTimeUtc)
            .Select(f => new Pin(Path.GetFileNameWithoutExtension(f), f)).ToList();
    }

    /// <summary>
    /// "pin" lines for the config. Shortcuts from Windows' own pin folder are copied next to the config
    /// (dock\name.lnk): unpinning a program from the taskbar later deletes the original.
    /// </summary>
    public static string ToConfigValue(string name, string target, string configPath)
    {
        var configDir = Path.GetDirectoryName(Path.GetFullPath(configPath))!;
        if (target.Contains(@"\User Pinned\", StringComparison.OrdinalIgnoreCase) && File.Exists(target))
        {
            var dir = Path.Combine(configDir, "dock");
            Directory.CreateDirectory(dir);
            var copy = Path.Combine(dir, Path.GetFileName(target));
            File.Copy(target, copy, overwrite: true);
            target = copy;
        }
        if (target.StartsWith(configDir + "\\", StringComparison.OrdinalIgnoreCase)) target = target[(configDir.Length + 1)..];
        return $"\"{target}\" \"{name.Replace("\"", "")}\"";
    }

    /// <summary>The full path of a "pin" target (relative ones are next to the config).</summary>
    public static string Resolve(string target, string configPath)
    {
        target = Environment.ExpandEnvironmentVariables(target);
        if (target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) || Path.IsPathRooted(target)) return target;
        return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(configPath))!, target);
    }
}

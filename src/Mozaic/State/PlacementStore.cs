using System.Globalization;
using System.Text;
using Mozaic.Core;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.State;

/// <summary>Where a window was before Mozaic touched it: its rectangle on the screen and, when it was maximized, the restored one.</summary>
internal readonly record struct SavedPlacement(IntPtr Hwnd, uint Pid, string ClassName, bool Maximized, Rect Window, Rect Normal);

/// <summary>
/// Remembers the size and position every window had before Mozaic tiled it, and puts the windows back when
/// Mozaic exits. The list is kept on disk too: a restart, or a start after a crash, still knows the original
/// positions instead of taking the tiled ones for them.
/// </summary>
internal sealed unsafe class PlacementStore(string path)
{
    private readonly Dictionary<IntPtr, SavedPlacement> _original = new();
    private Dictionary<IntPtr, SavedPlacement> _previousRun = new();
    private bool _dirty;

    public int Count => _original.Count;

    /// <summary>Reads what a run that did not exit cleanly (or is being restarted) left behind.</summary>
    public void Load()
    {
        _previousRun = new Dictionary<IntPtr, SavedPlacement>();
        try
        {
            if (!File.Exists(path)) return;
            foreach (var line in File.ReadAllLines(path))
                if (TryParse(line, out var p)) _previousRun[p.Hwnd] = p;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("cannot read window positions: " + e.Message);
        }
    }

    /// <summary>Call before the first change to a window. Later calls for the same window are ignored.</summary>
    public void Remember(IntPtr hwnd, uint pid, string className)
    {
        if (_original.TryGetValue(hwnd, out var known) && known.Pid == pid) return;
        SavedPlacement p;
        if (_previousRun.TryGetValue(hwnd, out var old) && old.Pid == pid && old.ClassName == className) p = old;
        else if (Capture(hwnd) is { } now) p = now with { Pid = pid, ClassName = className };
        else return;
        _original[hwnd] = p;
        _dirty = true;
    }

    public void Forget(IntPtr hwnd)
    {
        if (_original.Remove(hwnd)) _dirty = true;
    }

    private static SavedPlacement? Capture(IntPtr hwnd)
    {
        var wp = new WINDOWPLACEMENT { length = (uint)sizeof(WINDOWPLACEMENT) };
        if (!User32.GetWindowPlacement(hwnd, &wp)) return null;
        var rect = WindowQuery.WindowRect(hwnd);
        var normal = wp.rcNormalPosition.ToRect();
        bool maximized = User32.IsZoomed(hwnd);
        // A minimized window has no useful rectangle of its own: only the restored position counts.
        if (User32.IsIconic(hwnd)) rect = normal;
        return rect.IsEmpty && normal.IsEmpty ? null : new SavedPlacement(hwnd, 0, "", maximized, rect, normal);
    }

    /// <summary>Puts every window back. Nothing here waits for another process, so a frozen window can't block the exit.</summary>
    public int RestoreAll()
    {
        int n = 0;
        foreach (var p in _original.Values)
        {
            if (!User32.IsWindow(p.Hwnd) || WindowQuery.Pid(p.Hwnd) != p.Pid) continue;
            Restore(p);
            n++;
        }
        return n;
    }

    private static void Restore(SavedPlacement p)
    {
        const uint move = C.SWP_NOACTIVATE | C.SWP_NOZORDER | C.SWP_NOOWNERZORDER | C.SWP_ASYNCWINDOWPOS;
        bool minimized = User32.IsIconic(p.Hwnd);
        if (minimized || p.Maximized || User32.IsZoomed(p.Hwnd))
        {
            var wp = new WINDOWPLACEMENT
            {
                length = (uint)sizeof(WINDOWPLACEMENT),
                flags = C.WPF_ASYNCWINDOWPLACEMENT | (minimized && p.Maximized ? C.WPF_RESTORETOMAXIMIZED : 0),
                showCmd = (uint)(minimized ? C.SW_SHOWMINNOACTIVE : p.Maximized ? C.SW_MAXIMIZE : C.SW_SHOWNOACTIVATE),
                rcNormalPosition = RECT.From(p.Normal),
            };
            User32.SetWindowPlacement(p.Hwnd, &wp);
            if (minimized || p.Maximized) return;
        }
        int dpiBefore = Monitors.DpiForWindow(p.Hwnd), dpiAfter = Monitors.DpiForRect(p.Window);
        User32.SetWindowPos(p.Hwnd, 0, p.Window.Left, p.Window.Top, p.Window.Width, p.Window.Height, move);
        // Crossing to a monitor with another scaling, the app resizes itself first: ask again after that.
        if (dpiBefore != dpiAfter)
            User32.SetWindowPos(p.Hwnd, 0, p.Window.Left, p.Window.Top, p.Window.Width, p.Window.Height, move);
    }

    public void SaveIfChanged()
    {
        if (!_dirty) return;
        _dirty = false;
        try
        {
            var sb = new StringBuilder();
            foreach (var p in _original.Values) sb.Append(Format(p)).Append('\n');
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, sb.ToString());
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("cannot save window positions: " + e.Message);
        }
    }

    /// <summary>After a clean exit: the windows are back, so the next start looks at them afresh.</summary>
    public void Delete()
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static string Format(SavedPlacement p) => string.Create(CultureInfo.InvariantCulture,
        $"{(long)p.Hwnd}\t{p.Pid}\t{p.ClassName}\t{(p.Maximized ? 1 : 0)}\t{p.Window.Left}\t{p.Window.Top}\t{p.Window.Right}\t{p.Window.Bottom}\t{p.Normal.Left}\t{p.Normal.Top}\t{p.Normal.Right}\t{p.Normal.Bottom}");

    private static bool TryParse(string line, out SavedPlacement p)
    {
        p = default;
        var f = line.Split('\t');
        if (f.Length != 12) return false;
        var n = new long[12];
        for (int i = 0; i < 12; i++)
            if (i != 2 && !long.TryParse(f[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out n[i])) return false;
        p = new SavedPlacement((IntPtr)n[0], (uint)n[1], f[2], n[3] != 0,
            new Rect((int)n[4], (int)n[5], (int)n[6], (int)n[7]), new Rect((int)n[8], (int)n[9], (int)n[10], (int)n[11]));
        return true;
    }
}

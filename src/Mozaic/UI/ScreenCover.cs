using Mozaic.Core;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>Knows on which monitors a window covers everything: nothing of Mozaic may lie over a game or a film.</summary>
internal sealed class ScreenCover(WindowManager wm)
{
    private readonly Dictionary<Node, IntPtr> _covering = new();
    private readonly HashSet<Node> _managed = new();

    /// <summary>Told by the window manager after every layout pass; true when that changed.</summary>
    public bool SetManaged(Node output, bool fullscreen) => fullscreen ? _managed.Add(output) : _managed.Remove(output);

    public bool IsCovered(Node output) => _managed.Contains(output) || _covering.ContainsKey(output);

    /// <summary>Whether a window that moved may change the answer.</summary>
    public bool Concerns(IntPtr hwnd) => hwnd == User32.GetForegroundWindow() || _covering.ContainsValue(hwnd);

    /// <summary>Looks at the window in front again.</summary>
    public void Update()
    {
        var fg = User32.GetForegroundWindow();
        // The desktop, the Start menu or Task View cover the screen too, but they are no reason to hide.
        if (fg != 0 && !Win32Window.IsOwnWindow(fg) && WindowQuery.Pid(fg) != WindowQuery.OwnPid && wm.Options.ManageOnly == null &&
            !WindowRules.IsSystemClass(WindowQuery.ClassName(fg)))
        {
            var r = WindowQuery.FrameRect(fg);
            if (wm.OutputAt(r.CenterX, r.CenterY) is { } on)
            {
                if (Covers(fg, on.OutputRect)) _covering[on] = fg;
                else _covering.Remove(on);
            }
        }
        foreach (var (o, hwnd) in _covering.ToList())
            if (!wm.Tree.Outputs.Contains(o) || !Covers(hwnd, o.OutputRect)) _covering.Remove(o);
    }

    private static bool Covers(IntPtr hwnd, Rect monitor)
    {
        if (!User32.IsWindow(hwnd) || !User32.IsWindowVisible(hwnd) || User32.IsIconic(hwnd) || WindowQuery.IsCloaked(hwnd)) return false;
        var r = WindowQuery.FrameRect(hwnd);
        return r.Left <= monitor.Left && r.Top <= monitor.Top && r.Right >= monitor.Right && r.Bottom >= monitor.Bottom;
    }
}

using Mozaic.Native;

namespace Mozaic.UI;

/// <summary>A native popup menu whose entries carry their actions.</summary>
internal sealed class PopupMenu
{
    private readonly IntPtr _menu = User32.CreatePopupMenu();
    private readonly List<Action> _actions = new();
    private bool _separate;

    public PopupMenu Add(string text, Action action, bool isChecked = false, bool isDefault = false)
    {
        Flush();
        _actions.Add(action);
        // "&" would underline the next letter (window titles contain them).
        if (text.Length > 70) text = text[..69] + "…";
        User32.AppendMenuW(_menu, C.MF_STRING | (isChecked ? C.MF_CHECKED : 0), (nuint)_actions.Count, text.Replace("&", "&&"));
        if (isDefault) User32.SetMenuDefaultItem(_menu, (uint)_actions.Count, 0);
        return this;
    }

    public PopupMenu Header(string text)
    {
        Flush();
        User32.AppendMenuW(_menu, C.MF_STRING | C.MF_GRAYED, 0, text.Replace("&", "&&"));
        return this;
    }

    /// <summary>A line before the next entry (if there is one).</summary>
    public PopupMenu Separator()
    {
        _separate = User32.GetMenuItemCount(_menu) > 0;
        return this;
    }

    private void Flush()
    {
        if (_separate) User32.AppendMenuW(_menu, C.MF_SEPARATOR, 0, null);
        _separate = false;
    }

    /// <summary>Shows the menu above (x, y) and runs what was chosen. False when nothing was.</summary>
    public bool Show(IntPtr owner, int x, int y)
    {
        int id = Track(_menu, C.TPM_BOTTOMALIGN | C.TPM_CENTERALIGN, x, y, owner);
        User32.DestroyMenu(_menu);
        if (id <= 0 || id > _actions.Count) return false;
        _actions[id - 1]();
        return true;
    }

    private static bool s_open, s_leaving;

    public static bool IsOpen => s_open;

    /// <summary>
    /// Shows a menu and waits for the choice (0 = none). The menu runs its own message loop, in which everything
    /// else goes on: a second menu is refused, and <see cref="CloseForGood"/> ends the loop.
    /// </summary>
    public static int Track(IntPtr menu, uint flags, int x, int y, IntPtr owner)
    {
        if (s_open || s_leaving) return 0;
        s_open = true;
        try
        {
            User32.SetForegroundWindow(owner);
            int id = User32.TrackPopupMenu(menu, C.TPM_RIGHTBUTTON | C.TPM_RETURNCMD | C.TPM_NONOTIFY | flags, x, y, 0, owner, 0);
            User32.PostMessageW(owner, C.WM_NULL, 0, 0);
            return id;
        }
        finally
        {
            s_open = false;
        }
    }

    /// <summary>
    /// Closes the open menu, if any, and lets no other open (main thread). Needed before the program ends: the
    /// message loop of a menu keeps WM_QUIT for itself, and the process would stay until the exit watchdog ends it.
    /// </summary>
    public static void CloseForGood()
    {
        s_leaving = true;
        if (s_open) User32.EndMenu();
    }
}

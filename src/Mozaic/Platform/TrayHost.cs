using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Mozaic.Core;
using Mozaic.Native;

namespace Mozaic.Platform;

/// <summary>One icon in the notification area, as its program described it.</summary>
internal sealed record TrayItem(IntPtr Hwnd, uint Id, Guid Guid, uint Callback, uint Version, string Tip, bool ShowTip, bool Hidden, string Process, PixelImage? Icon)
{
    public string Key => Guid != Guid.Empty ? Guid.ToString("N") : $"{(long)Hwnd}:{Id}";

    /// <summary>Tells the program about a mouse event on its icon, the way Explorer does.</summary>
    public void Notify(uint message, int x, int y)
    {
        if (!User32.IsWindow(Hwnd)) return;
        // Its menu or window must be allowed to come to the front.
        User32.AllowSetForegroundWindow(WindowQuery.Pid(Hwnd));
        bool own = WindowQuery.Pid(Hwnd) == WindowQuery.OwnPid;
        void Send(uint m)
        {
            var (w, l) = Version >= 4
                ? ((IntPtr)(((y & 0xFFFF) << 16) | (x & 0xFFFF)), (IntPtr)((Id & 0xFFFF) << 16 | m))
                : ((IntPtr)Id, (IntPtr)m);
            // Mozaic's own icon: sending would open its menu inside this call, and a second one for the next message.
            if (own) User32.PostMessageW(Hwnd, Callback, w, l);
            else User32.SendNotifyMessageW(Hwnd, Callback, w, l);
        }
        Send(message);
        if (Version < 3) return;
        if (message == C.WM_LBUTTONUP) Send(C.NIN_SELECT);
        else if (message == C.WM_RBUTTONUP) Send(C.WM_CONTEXTMENU);
    }
}

/// <summary>
/// Receives the notification area icons of all programs. Windows has no API to read them: programs send them to
/// the first window of class "Shell_TrayWnd", so Mozaic keeps such a window above Explorer's (as other taskbar
/// replacements do) and passes everything on, so Explorer stays up to date — for its notifications, and for the
/// moment Mozaic exits. Runs on its own thread: programs wait for the answer.
/// </summary>
internal sealed unsafe class TrayHost
{
    private const string TrayClass = "Shell_TrayWnd";
    private const uint TraySignature = 0x34753423;
    private const uint NIM_SETFOCUS = 3, NIF_STATE = 8, NIF_GUID = 0x20, NIS_HIDDEN = 1;
    private const uint WM_COPYDATA = 0x004A;

    private static TrayHost? s_current;

    // Explorer's own volume, network, battery, … icons: the dock has its own.
    private static readonly HashSet<Guid> SystemIcons = new()
    {
        new("7820AE73-23E3-4229-82C1-E41CB67D5B9C"), new("7820AE74-23E3-4229-82C1-E41CB67D5B9C"),
        new("7820AE75-23E3-4229-82C1-E41CB67D5B9C"), new("7820AE76-23E3-4229-82C1-E41CB67D5B9C"),
        new("7820AE77-23E3-4229-82C1-E41CB67D5B9C"), new("7820AE78-23E3-4229-82C1-E41CB67D5B9C"),
    };

    private readonly List<TrayItem> _items = new();
    private readonly Action<IReadOnlyList<TrayItem>> _changed;
    private Thread? _thread;
    private IntPtr _hwnd;
    private uint _threadId;
    private volatile IReadOnlyList<TrayItem>? _snapshot;
    private int _posted;

    /// <summary>Where the dock draws each icon (screen coordinates), for programs that ask.</summary>
    public ConcurrentDictionary<string, Rect> Positions { get; } = new();

    /// <param name="changed">Called on the main thread with the current icons.</param>
    public TrayHost(Action<IReadOnlyList<TrayItem>> changed) => _changed = changed;

    public void Start()
    {
        s_current = this;
        _thread = new Thread(Run) { IsBackground = true, Name = "notification area" };
        _thread.Start();
    }

    public void Stop()
    {
        if (_threadId != 0) User32.PostThreadMessageW(_threadId, C.WM_QUIT, 0, 0);
        _thread?.Join(1000);
        _thread = null;
    }

    /// <summary>Explorer's taskbar window (never ours), or 0.</summary>
    public static IntPtr ExplorerTray()
    {
        IntPtr h = 0;
        while ((h = User32.FindWindowExW(0, h, TrayClass, null)) != 0)
            if (WindowQuery.Pid(h) != WindowQuery.OwnPid) return h;
        return 0;
    }

    private void Run()
    {
        try
        {
            _threadId = Kernel32.GetCurrentThreadId();
            Register(TrayClass);
            Register("TrayNotifyWnd");
            var real = ExplorerTray();
            var r = real != 0 ? WindowQuery.WindowRect(real) : new Rect(0, 0, 1, 1);
            // Never shown; only its class and its place in the z-order matter.
            _hwnd = User32.CreateWindowExW(C.WS_EX_TOOLWINDOW | C.WS_EX_TOPMOST | C.WS_EX_NOACTIVATE, TrayClass, "", C.WS_POPUP,
                r.Left, r.Top, Math.Max(1, r.Width), Math.Max(1, r.Height), 0, 0, Win32Window.Instance, 0);
            if (_hwnd == 0)
            {
                Log.Warn("notification area: could not create the window, error " + Marshal.GetLastPInvokeError());
                return;
            }
            User32.CreateWindowExW(0, "TrayNotifyWnd", "", C.WS_CHILD, 0, 0, 1, 1, _hwnd, 0, Win32Window.Instance, 0);
            StayOnTop();
            // Ask every program to add its icon again (what Explorer does after it restarts).
            const int broadcast = 0xFFFF;
            User32.SendNotifyMessageW(broadcast, User32.RegisterWindowMessageW("TaskbarCreated"), 0, 0);
            User32.SetTimer(_hwnd, 1, 1000, 0);
            MSG msg;
            while (User32.GetMessageW(&msg, 0, 0, 0) > 0)
            {
                User32.TranslateMessage(&msg);
                User32.DispatchMessageW(&msg);
            }
        }
        catch (Exception e)
        {
            Log.Error("notification area", e);
        }
        finally
        {
            if (_hwnd != 0) User32.DestroyWindow(_hwnd);
            _hwnd = 0;
        }
    }

    private static void Register(string name)
    {
        var namePtr = Marshal.StringToHGlobalUni(name);
        var wc = new WNDCLASSEXW
        {
            cbSize = (uint)sizeof(WNDCLASSEXW),
            lpfnWndProc = &WndProc,
            hInstance = Win32Window.Instance,
            lpszClassName = (char*)namePtr,
        };
        User32.RegisterClassExW(&wc); // already registered after a restart of the host: fine
    }

    /// <summary>Programs find the topmost window of the class: that has to stay ours.</summary>
    private void StayOnTop()
    {
        if (User32.FindWindowW(TrayClass, null) == _hwnd) return;
        User32.SetWindowPos(_hwnd, C.HWND_TOPMOST, 0, 0, 0, 0, C.SWP_NOMOVE | C.SWP_NOSIZE | C.SWP_NOACTIVATE);
    }

    [UnmanagedCallersOnly]
    private static IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        var host = s_current;
        if (host != null && host._hwnd == hwnd)
        {
            try
            {
                switch (msg)
                {
                    case C.WM_TIMER:
                        host.StayOnTop();
                        host.RemoveDead();
                        return 0;
                    case WM_COPYDATA:
                        return host.OnCopyData(wParam, lParam);
                    case C.WM_COMMAND:
                    case >= C.WM_USER and < 0xC000:
                        // Undocumented requests to the taskbar ("minimize all windows", …).
                        return Forward(msg, wParam, lParam, out _);
                }
            }
            catch (Exception e)
            {
                Log.Error("notification area message 0x" + msg.ToString("X"), e);
            }
        }
        return User32.DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    private static IntPtr Forward(uint msg, IntPtr wParam, IntPtr lParam, out bool delivered)
    {
        var real = ExplorerTray();
        IntPtr result = 0;
        delivered = real != 0 && User32.SendMessageTimeoutW(real, msg, wParam, lParam, C.SMTO_ABORTIFHUNG, 1500, out result) != 0;
        return result;
    }

    private IntPtr OnCopyData(IntPtr wParam, IntPtr lParam)
    {
        var data = (COPYDATASTRUCT*)lParam;
        const int trayMessage = 1, whereIsIcon = 3;
        switch ((long)data->dwData)
        {
            case trayMessage:
            {
                var explorer = Forward(WM_COPYDATA, wParam, lParam, out _);
                var ours = OnNotifyIcon((byte*)data->lpData, (int)data->cbData);
                return ours ?? explorer;
            }
            case whereIsIcon when WhereIs((byte*)data->lpData, (int)data->cbData) is { } position:
                return position;
            default:
                // App bar messages (docked tool windows, "where is the taskbar") and the rest: Explorer's business.
                return Forward(WM_COPYDATA, wParam, lParam, out _);
        }
    }

    /// <summary>Handles Shell_NotifyIcon. The data has the 32-bit layout on every Windows. Null = not for us.</summary>
    private IntPtr? OnNotifyIcon(byte* p, int length)
    {
        const int header = 8, minimum = header + 24;
        if (length < minimum || *(uint*)p != TraySignature) return null;
        uint message = *(uint*)(p + 4);
        byte* nid = p + header;
        int size = length - header;
        uint U32(int offset) => offset + 4 <= size ? *(uint*)(nid + offset) : 0;
        var hwnd = (IntPtr)(int)U32(4);
        uint id = U32(8), flags = U32(12);
        const int offTip = 24, offState = 280, offStateMask = 284, offVersion = 800, offGuid = 936;
        var guid = (flags & NIF_GUID) != 0 && offGuid + 16 <= size ? *(Guid*)(nid + offGuid) : Guid.Empty;
        if (SystemIcons.Contains(guid)) return null;

        int index = _items.FindIndex(i => guid != Guid.Empty ? i.Guid == guid : i.Hwnd == hwnd && i.Id == id);
        // A modification may leave out the GUID the icon was added with.
        if (index < 0 && guid != Guid.Empty) index = _items.FindIndex(i => i.Hwnd == hwnd && i.Id == id);
        switch (message)
        {
            case C.NIM_DELETE:
                if (index < 0) return 0;
                Positions.TryRemove(_items[index].Key, out _);
                _items.RemoveAt(index);
                Publish();
                return 1;
            case NIM_SETFOCUS:
                return index >= 0 ? 1 : 0;
            case C.NIM_SETVERSION:
                if (index < 0) return 0;
                _items[index] = _items[index] with { Version = U32(offVersion) };
                Publish();
                return 1;
            case C.NIM_ADD:
            case C.NIM_MODIFY:
                break;
            default:
                return null;
        }
        // Unknown icon: "no" makes well-behaved programs add it again.
        if (index < 0 && message == C.NIM_MODIFY) return 0;

        var item = index >= 0 ? _items[index] : new TrayItem(hwnd, id, guid, 0, 0, "", true, false, ProcessName(hwnd), null);
        if (index >= 0 && message == C.NIM_ADD) item = item with { Hwnd = hwnd, Id = id, Hidden = false };
        if ((flags & C.NIF_MESSAGE) != 0) item = item with { Callback = U32(16) };
        if ((flags & C.NIF_ICON) != 0) item = item with { Icon = PixelImage.FromIcon((IntPtr)(int)U32(20)) ?? item.Icon };
        if ((flags & C.NIF_TIP) != 0)
        {
            var text = new ReadOnlySpan<char>(nid + offTip, Math.Clamp((size - offTip) / 2, 0, 128));
            int end = text.IndexOf('\0');
            item = item with { Tip = new string(end >= 0 ? text[..end] : text).Trim(), ShowTip = (flags & C.NIF_SHOWTIP) != 0 || item.Version < 4 };
        }
        if ((flags & NIF_STATE) != 0 && (U32(offStateMask) & NIS_HIDDEN) != 0) item = item with { Hidden = (U32(offState) & NIS_HIDDEN) != 0 };
        if (index >= 0) _items[index] = item;
        else _items.Add(item);
        Publish();
        return 1;
    }

    // (the shared process name cache belongs to the main thread)
    private static string ProcessName(IntPtr hwnd)
    {
        var h = Kernel32.OpenProcess(C.PROCESS_QUERY_LIMITED_INFORMATION, false, WindowQuery.Pid(hwnd));
        if (h == 0) return "";
        var buf = stackalloc char[1024];
        uint size = 1024;
        bool ok = Kernel32.QueryFullProcessImageNameW(h, 0, buf, ref size);
        Kernel32.CloseHandle(h);
        return ok ? Path.GetFileName(new string(buf, 0, (int)size)) : "";
    }

    /// <summary>Shell_NotifyIconGetRect: programs place their pop-ups next to their icon.</summary>
    private IntPtr? WhereIs(byte* p, int length)
    {
        // magic, message, size, padding, window, id, guid
        if (length < 40) return null;
        uint message = *(uint*)(p + 4), id = *(uint*)(p + 20);
        var hwnd = (IntPtr)(int)*(uint*)(p + 16);
        var guid = *(Guid*)(p + 24);
        var item = _items.Find(i => guid != Guid.Empty ? i.Guid == guid : i.Hwnd == hwnd && i.Id == id);
        if (item == null || !Positions.TryGetValue(item.Key, out var r)) return null;
        static IntPtr Pack(int lo, int hi) => (IntPtr)(((hi & 0xFFFF) << 16) | (lo & 0xFFFF));
        return message switch
        {
            1 => Pack(r.Left, r.Top),
            2 => Pack(r.Width, r.Height),
            _ => null,
        };
    }

    /// <summary>Icons of programs that ended without removing them.</summary>
    private void RemoveDead()
    {
        int n = _items.RemoveAll(i =>
        {
            if (User32.IsWindow(i.Hwnd)) return false;
            Positions.TryRemove(i.Key, out _);
            return true;
        });
        if (n > 0) Publish();
    }

    /// <summary>At most one update waits on the main thread, however fast an icon is animated.</summary>
    private void Publish()
    {
        _snapshot = _items.ToArray();
        if (Interlocked.Exchange(ref _posted, 1) == 1) return;
        Dispatcher.Post(() =>
        {
            Interlocked.Exchange(ref _posted, 0);
            if (_snapshot is { } s) _changed(s);
        });
    }
}

/// <summary>
/// Hides the Windows taskbar on all monitors while Mozaic runs. Explorer shows it again on some occasions
/// (Start menu, new monitor, restart of Explorer), so it is watched. A marker file remembers that it is hidden:
/// if Mozaic is killed, its next start brings it back when the config no longer hides it.
/// </summary>
internal sealed class WindowsTaskbar(string markerFile)
{
    private bool _hide;

    public bool Hidden => _hide;

    private static IEnumerable<IntPtr> All()
    {
        foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
        {
            IntPtr h = 0;
            while ((h = User32.FindWindowExW(0, h, cls, null)) != 0)
                if (WindowQuery.Pid(h) != WindowQuery.OwnPid) yield return h;
        }
    }

    public void Set(bool hide)
    {
        bool leftHidden = File.Exists(markerFile);
        if (hide == _hide && (hide || !leftHidden)) return;
        _hide = hide;
        try
        {
            if (hide) File.WriteAllText(markerFile, "The Windows taskbar was hidden by Mozaic.\n");
            else File.Delete(markerFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("taskbar marker: " + e.Message);
        }
        if (hide) Enforce();
        else ShowNow();
    }

    /// <summary>Hides taskbars that are visible although they shouldn't be (asynchronous, cannot block).</summary>
    public void Enforce()
    {
        if (!_hide) return;
        foreach (var h in All())
            if (User32.IsWindowVisible(h)) User32.ShowWindowAsync(h, C.SW_HIDE);
    }

    /// <summary>Shows the taskbars again; cannot block, so it is safe on every way out.</summary>
    public static void ShowNow()
    {
        foreach (var h in All())
            if (!User32.IsWindowVisible(h)) User32.ShowWindowAsync(h, C.SW_SHOWNA);
    }

    /// <summary>The work area of a monitor without the strip Windows still reserves for the hidden taskbar.</summary>
    public Rect Reclaim(Rect workArea, Rect monitor)
    {
        if (!_hide) return workArea;
        foreach (var h in All())
        {
            var r = WindowQuery.WindowRect(h);
            if (r.IsEmpty || !monitor.Contains(r.CenterX, r.CenterY)) continue;
            // The taskbar is a full-width strip at the bottom (or the top) of its monitor.
            if (r.Width < monitor.Width / 2) continue;
            if (r.Bottom >= monitor.Bottom && Math.Abs(workArea.Bottom - r.Top) <= 2) workArea = workArea with { Bottom = monitor.Bottom };
            else if (r.Top <= monitor.Top && Math.Abs(workArea.Top - r.Bottom) <= 2) workArea = workArea with { Top = monitor.Top };
        }
        return workArea;
    }
}

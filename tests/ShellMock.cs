// Stand-ins for the dock test (compiled by dock-test.ps1): "taskbar" is a window that looks like Explorer's taskbar
// to other programs, "icon" a program with a notification area icon. Both write what happens to a log file.
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;

static class ShellMock
{
    delegate IntPtr WndProcDelegate(IntPtr h, uint m, IntPtr w, IntPtr l);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WNDCLASS { public uint style; public WndProcDelegate proc; public int cls, wnd; public IntPtr inst, icon, cursor, brush; public string menu, name; }
    [StructLayout(LayoutKind.Sequential)]
    struct MSG { public IntPtr hwnd; public uint message; public IntPtr w, l; public uint time; public int x, y; }
    [StructLayout(LayoutKind.Sequential)]
    struct COPYDATA { public IntPtr data; public int size; public IntPtr ptr; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NID
    {
        public int size; public IntPtr hwnd; public uint id, flags, callback; public IntPtr icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string tip;
        public uint state, mask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string info;
        public uint version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string title;
        public uint infoFlags; public Guid guid; public IntPtr balloon;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct NIDENT { public int size; public IntPtr hwnd; public uint id; public Guid guid; }
    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int l, t, r, b; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassW(ref WNDCLASS c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
    [DllImport("user32.dll")] static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern int GetMessageW(out MSG m, IntPtr h, uint a, uint b);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref MSG m);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string s);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetThreadDesktop(uint tid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetUserObjectInformationW(IntPtr h, int i, System.Text.StringBuilder s, int n, out int need);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint m, ref NID d);
    [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref NIDENT id, out RECT r);

    static string log;
    static uint created;
    static WndProcDelegate keep;
    static IntPtr icon;
    static bool isIcon;

    static void Log(string s) { lock (log) File.AppendAllText(log, s + "\r\n"); }

    /// <summary>Program and desktop of the window an icon belongs to.</summary>
    static string Sender(COPYDATA c)
    {
        if (c.data != (IntPtr)1 || c.size < 16) return "?";
        uint pid;
        uint tid = GetWindowThreadProcessId((IntPtr)Marshal.ReadInt32(c.ptr, 12), out pid);
        var s = new System.Text.StringBuilder(128);
        int need;
        GetUserObjectInformationW(GetThreadDesktop(tid), 2, s, 256, out need);
        string name = "";
        try { name = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; } catch (ArgumentException) { }
        return name + " on " + s;
    }

    static NID Data(IntPtr h)
    {
        var d = new NID { hwnd = h, id = 7, flags = 1 | 2 | 4 | 0x80, callback = 0x8001, icon = icon, tip = "Mock icon", version = 4 };
        d.size = Marshal.SizeOf(typeof(NID));
        return d;
    }

    static void Add(IntPtr h)
    {
        var d = Data(h);
        Log("add " + Shell_NotifyIconW(0, ref d));
        Log("version " + Shell_NotifyIconW(4, ref d));
    }

    static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        if (isIcon)
        {
            if (m == created) { Log("taskbar created"); Add(h); return IntPtr.Zero; }
            if (m == 0x8001)
            {
                Log("event 0x" + ((long)l & 0xFFFF).ToString("X") + " id " + (((long)l >> 16) & 0xFFFF) + " at " + (short)((long)w & 0xFFFF) + "," + (short)(((long)w >> 16) & 0xFFFF));
                if (((long)l & 0xFFFF) == 0x400)
                {
                    var id = new NIDENT { hwnd = h, id = 7 };
                    id.size = Marshal.SizeOf(typeof(NIDENT));
                    RECT r;
                    int hr = Shell_NotifyIconGetRect(ref id, out r);
                    Log("rect 0x" + hr.ToString("X") + " " + r.l + "," + r.t + "," + r.r + "," + r.b);
                }
                return IntPtr.Zero;
            }
            if (m == 0x10) { var d = Data(h); Log("delete " + Shell_NotifyIconW(2, ref d)); Environment.Exit(0); }
        }
        else
        {
            if (m == 0x18) Log(w != IntPtr.Zero ? "shown" : "hidden");
            if (m == 0x4A)
            {
                var c = (COPYDATA)Marshal.PtrToStructure(l, typeof(COPYDATA));
                Log("copydata " + c.data + " message " + (c.size >= 8 ? Marshal.ReadInt32(c.ptr, 4) : -1) + " from " + Sender(c));
                return (IntPtr)1;
            }
        }
        return DefWindowProcW(h, m, w, l);
    }

    static void Main(string[] args)
    {
        isIcon = args[0] == "icon";
        log = args[1];
        created = RegisterWindowMessageW("TaskbarCreated");
        keep = Proc;
        icon = SystemIcons.Shield.Handle;
        var c = new WNDCLASS { proc = keep, name = isIcon ? "MozaicMockIcon" : "Shell_TrayWnd" };
        RegisterClassW(ref c);
        int sw = GetSystemMetrics(0), sh = GetSystemMetrics(1);
        IntPtr h = isIcon
            ? CreateWindowExW(0, c.name, "mock icon", 0x80000000, 0, 0, 10, 10, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero)
            : CreateWindowExW(8 | 0x80, c.name, "", 0x80000000 | 0x10000000, 0, sh - 48, sw, 48, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        Log("window " + h);
        if (isIcon) Add(h);
        MSG m;
        while (GetMessageW(out m, IntPtr.Zero, 0, 0) > 0) DispatchMessageW(ref m);
    }
}

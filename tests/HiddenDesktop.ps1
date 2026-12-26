# A separate, invisible desktop for tests, so nothing of them touches the real one. Dot-source this file.
Add-Type -Namespace MzDock -Name Desk -MemberDefinition @'
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
struct STARTUPINFO { public int cb; public string r, desktop, title; public int x, y, w, h, cw, ch, fill, flags; public short show, r2; public IntPtr p, i, o, e; }
[StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr process, thread; public int pid, tid; }
[StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktopW(string name, IntPtr dev, IntPtr mode, int flags, uint access, IntPtr sa);
[DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr h);
[DllImport("user32.dll", SetLastError = true)] static extern bool SetThreadDesktop(IntPtr h);
[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessW(string app, System.Text.StringBuilder cmd, IntPtr a, IntPtr b, bool inherit, uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
[DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
[DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
[DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
[DllImport("user32.dll")] static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
[DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
[DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr p, IntPtr a, string c, string t);
[DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
static IntPtr desk;
static string Name;
public static void Open() { Open("MozaicDockTest"); }
public static void Open(string name) { Name = name; desk = CreateDesktopW(Name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero); if (desk == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(); }
public static void Close() { if (desk != IntPtr.Zero) CloseDesktop(desk); desk = IntPtr.Zero; }
public static int Start(string commandLine) {
    var si = new STARTUPINFO(); si.cb = Marshal.SizeOf(si); si.desktop = "WinSta0\\" + Name;
    PROCESS_INFORMATION pi;
    if (!CreateProcessW(null, new System.Text.StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero, null, ref si, out pi)) throw new System.ComponentModel.Win32Exception();
    CloseHandle(pi.process); CloseHandle(pi.thread);
    return pi.pid;
}
// Window functions only see the windows of the calling thread's desktop.
static void On(System.Action a) {
    System.Exception error = null;
    var t = new System.Threading.Thread(() => { try { if (!SetThreadDesktop(desk)) throw new System.ComponentModel.Win32Exception(); a(); } catch (System.Exception e) { error = e; } });
    t.Start(); t.Join();
    if (error != null) throw error;
}
public static bool Visible(long h) { bool v = false; On(() => v = IsWindowVisible((IntPtr)h)); return v; }
public static string Rect(long h) { var s = ""; On(() => { RECT r; GetWindowRect((IntPtr)h, out r); s = r.Left + "," + r.Top + "," + r.Right + "," + r.Bottom; }); return s; }
public static void Post(long h, uint m, long w, long l) { On(() => PostMessageW((IntPtr)h, m, (IntPtr)w, (IntPtr)l)); }
public static void Show(long h, int c) { On(() => ShowWindow((IntPtr)h, c)); }
public static bool MenuOpen(int pid) {
    bool found = false;
    On(() => { IntPtr h = IntPtr.Zero; while ((h = FindWindowExW(IntPtr.Zero, h, "#32768", null)) != IntPtr.Zero) { int p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) found = true; } });
    return found;
}
'@

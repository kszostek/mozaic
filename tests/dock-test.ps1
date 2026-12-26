<#
  Tests what the dock does with the Windows shell: hiding the taskbar, taking over the notification area, showing
  running programs, and putting everything back on exit.

  Nothing of it touches your desktop. The test runs on a separate, invisible desktop (CreateDesktop) with a stand-in
  for Explorer's taskbar and a program with a notification area icon (ShellMock.cs).

  Usage:  powershell -ExecutionPolicy Bypass -File tests\dock-test.ps1 [-Configuration Debug] [-Published] [-Bin <folder>]
  -Published tests the programs in .\publish, -Bin those in any other folder.
#>
param([string]$Configuration = 'Debug', [switch]$Published, [string]$Bin)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$exe = Join-Path $root "src\Mozaic\bin\$Configuration\net10.0-windows\Mozaic.exe"
$msg = Join-Path $root "src\MozaicMsg\bin\$Configuration\net10.0-windows\mozaic-msg.exe"
if ($Published) { $Bin = Join-Path $root 'publish' }
if ($Bin) { $exe = Join-Path $Bin 'Mozaic.exe'; $msg = Join-Path $Bin 'mozaic-msg.exe' }
if (-not (Test-Path $exe) -or -not (Test-Path $msg)) { throw "Build first: dotnet build -c $Configuration" }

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
const string Name = "MozaicDockTest";
public static void Open() { desk = CreateDesktopW(Name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero); if (desk == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(); }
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

$script:fail = 0; $script:pass = 0
function Check([string]$name, [bool]$ok, [string]$detail = '') {
    if ($ok) { $script:pass++; Write-Host "  PASS  $name" -ForegroundColor Green }
    else { $script:fail++; Write-Host "  FAIL  $name  $detail" -ForegroundColor Red }
}
function Ask([string]$type) { $o = & $msg --instance docktest -r -t $type; if ($o) { $o | Out-String | ConvertFrom-Json } }
function Cmd([string]$c) { & $msg --instance docktest -r $c | Out-Null; Start-Sleep -Milliseconds 700 }
function LogOf([string]$name) { $f = Join-Path $tmp "$name.log"; if (Test-Path $f) { @(Get-Content $f) } else { @() } }
function HandleOf([string]$name) { $l = LogOf $name | Where-Object { $_ -like 'window *' } | Select-Object -First 1; [long]("$l" -replace 'window ', '') }
function WaitFor([scriptblock]$what, [int]$seconds = 6) {
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) { if (& $what) { return $true }; Start-Sleep -Milliseconds 150 }
    return $false
}
function StartMozaic([string]$more = '--no-tray') { $script:pids += [MzDock.Desk]::Start("`"$exe`" --instance docktest --config `"$cfg`" --manage-only ^MZTEST --test-shell --no-hotkeys $more --debug"); $script:pids[-1] }
# Programs that watch for new desktops (a VPN client, for example) may add their own icon here: look only at ours.
function MockIcons { @((Ask get_dock).tray | Where-Object { $_.tip -eq 'Mock icon' }) }
# Mouse messages to a panel, at the middle of a rectangle on the screen.
function MouseAt([string]$panel, $rect, [int[]]$messages) {
    $h = ((Ask get_dock).docks[0].panels | Where-Object name -eq $panel).handle
    $o = [MzDock.Desk]::Rect($h) -split ','
    $x = $rect.x + [int]($rect.width / 2) - [int]$o[0]; $y = $rect.y + [int]($rect.height / 2) - [int]$o[1]
    foreach ($m in $messages) { [MzDock.Desk]::Post($h, $m, 0, ($y -shl 16) -bor ($x -band 0xFFFF)) }
}

$tmp = Join-Path $env:TEMP 'mozaic-dock-test'
Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $tmp | Out-Null
$data = Join-Path $env:LOCALAPPDATA 'Mozaic\instances\docktest'
Remove-Item -Recurse -Force $data -ErrorAction SilentlyContinue
$cfg = Join-Path $tmp 'config'
$text = @'
gaps inner 10
bar {
    position top
}
dock {
    hide_taskbar yes
    pin "C:\Windows\System32\notepad.exe" "Notepad"
    pin "C:\Windows\explorer.exe" "Explorer"
    graphs cpu ram
}
'@
[IO.File]::WriteAllText($cfg, $text)
$mock = Join-Path $tmp 'ShellMock.exe'
Add-Type -Path (Join-Path $PSScriptRoot 'ShellMock.cs') -OutputAssembly $mock -OutputType WindowsApplication -ReferencedAssemblies System.Drawing

$script:pids = @()
[MzDock.Desk]::Open()
try {
    Write-Host 'Before Mozaic (stand-in taskbar, a tray program, two windows):'
    $script:pids += [MzDock.Desk]::Start("`"$mock`" taskbar `"$tmp\taskbar.log`"")
    Check 'stand-in taskbar runs' (WaitFor { HandleOf taskbar })
    $script:pids += [MzDock.Desk]::Start("`"$mock`" icon `"$tmp\icon.log`"")
    Check 'the program put its icon on the old taskbar' (WaitFor { (LogOf icon) -contains 'version True' }) ((LogOf icon) -join '; ')
    foreach ($n in 'A', 'B') { $script:pids += [MzDock.Desk]::Start("`"$exe`" --test-window `"MZTEST $n`"") }
    Start-Sleep -Milliseconds 1500
    $bar = HandleOf taskbar

    Write-Host 'With Mozaic:'
    $wm = StartMozaic
    Check 'Mozaic answers' (WaitFor { try { (Ask get_dock).docks.Count -eq 1 } catch { $false } } 10)
    Check 'taskbar is hidden' (WaitFor { -not [MzDock.Desk]::Visible($bar) })
    Check 'marker file remembers it' (Test-Path (Join-Path $data 'taskbar-hidden.txt'))
    Check 'the icon moved to the dock' (WaitFor { @((Ask get_dock).tray | Where-Object { $_.tip -eq 'Mock icon' -and $_.icon }).Count -eq 1 }) ((Ask get_dock).tray | ConvertTo-Json -Compress)
    Check 'the program was told about the new taskbar' ((LogOf icon) -contains 'taskbar created')
    Check 'everything is passed on to the old taskbar' (@(LogOf taskbar | Where-Object { $_ -like 'copydata 1 message 0 from ShellMock*' }).Count -ge 2) ((LogOf taskbar) -join '; ')
    Check 'pinned and running programs' (WaitFor { $a = (Ask get_dock).apps; @($a | Where-Object pinned).Count -eq 2 -and @($a | Where-Object { -not $_.pinned -and $_.windows -eq 2 }).Count -eq 1 }) ((Ask get_dock).apps | ConvertTo-Json -Compress)
    Check 'icons and wallpaper are loaded' (WaitFor { $d = Ask get_dock; -not @($d.apps | Where-Object { -not $_.icon }).Count -and $d.docks[0].glass })
    $d = Ask get_dock
    Check 'three groups of glass' ((($d.docks[0].panels | ForEach-Object name) -join ',') -eq 'graphs,apps,tray') (($d.docks[0].panels | ForEach-Object name) -join ',')
    Check 'all panels are visible' (-not @($d.docks[0].panels | Where-Object { -not [MzDock.Desk]::Visible($_.handle) }).Count)
    $p = $d.docks[0].panels
    Check 'groups do not overlap' ($p[0].rect.x + $p[0].rect.width -lt $p[1].rect.x -and $p[1].rect.x + $p[1].rect.width -lt $p[2].rect.x)
    $out = (Ask get_outputs)[0]
    Check 'windows end above the dock' ($out.work_area.y + $out.work_area.height -le $p[0].rect.y) "work area $($out.work_area | ConvertTo-Json -Compress), dock $($p[0].rect | ConvertTo-Json -Compress)"
    Check 'the space of the hidden taskbar is used' ($p[0].rect.y + $p[0].rect.height -gt $out.rect.height - 40)
    # In the order the windows were given; saved before Mozaic changed them.
    Check 'positions from before Mozaic are saved' (@(Get-Content (Join-Path $data 'window-positions.txt')).Count -ge 2)

    Write-Host 'Clicks on the tray icon:'
    $t = ((Ask get_dock).docks[0].tray_icons | Where-Object tip -eq 'Mock icon').rect
    $x = $t.x + [int]($t.width / 2); $y = $t.y + [int]($t.height / 2)
    MouseAt tray $t 0x201, 0x202, 0x204, 0x205
    $want = 'event 0x201 id 7', 'event 0x202 id 7', 'event 0x400 id 7', 'event 0x204 id 7', 'event 0x205 id 7', 'event 0x7B id 7'
    Check 'the program gets them like from Explorer' (WaitFor { $got = LogOf icon; -not @($want | Where-Object { $e = $_; -not ($got | Where-Object { $_ -like "$e*" }) }).Count }) ((LogOf icon) -join '; ')
    Check 'with the position of the mouse' (@(LogOf icon | Where-Object { $_ -eq "event 0x202 id 7 at $x,$y" }).Count -eq 1)
    Check 'and it can ask where its icon is' (@(LogOf icon | Where-Object { $_ -eq "rect 0x0 $($t.x),$($t.y),$($t.x + $t.width),$($t.y + $t.height)" }).Count -eq 1) ((LogOf icon | Where-Object { $_ -like 'rect*' }) -join '; ')

    Write-Host 'Staying in control:'
    [MzDock.Desk]::Show($bar, 5)
    Check 'a taskbar that shows itself is hidden again' (WaitFor { -not [MzDock.Desk]::Visible($bar) } 3)
    Cmd 'taskbar show'
    Check 'taskbar show' (WaitFor { [MzDock.Desk]::Visible($bar) })
    Cmd 'taskbar hide'
    Check 'taskbar hide' (WaitFor { -not [MzDock.Desk]::Visible($bar) })
    Cmd 'dock hide'
    Check 'dock hide brings the taskbar back' ((WaitFor { [MzDock.Desk]::Visible($bar) }) -and @((Ask get_dock).docks).Count -eq 0)
    Cmd 'dock show'
    Check 'dock show' ((WaitFor { -not [MzDock.Desk]::Visible($bar) }) -and @((Ask get_dock).docks).Count -eq 1)
    Check 'the tray icon is back too' (WaitFor { @(MockIcons).Count -eq 1 })
    Cmd 'fullscreen enable'
    Check 'a fullscreen window hides the dock' (WaitFor { -not (Ask get_dock).docks[0].visible })
    Cmd 'fullscreen disable'
    Check 'and gives it back' (WaitFor { (Ask get_dock).docks[0].visible })
    Stop-Process -Id $script:pids[1] -Force
    Check 'the icon of a program that died disappears' (WaitFor { @(MockIcons).Count -eq 0 })

    Write-Host 'Leaving:'
    Cmd 'exit'
    Check 'the process ends' (WaitFor { -not (Get-Process -Id $wm -ErrorAction SilentlyContinue) } 9)
    Check 'the taskbar is back' ([MzDock.Desk]::Visible($bar))
    Check 'no marker file is left' (-not (Test-Path (Join-Path $data 'taskbar-hidden.txt')))

    Write-Host 'After a crash:'
    $wm = StartMozaic
    WaitFor { -not [MzDock.Desk]::Visible($bar) } 10 | Out-Null
    Stop-Process -Id $wm -Force
    Start-Sleep -Milliseconds 500
    Check 'killed while the taskbar is hidden' (-not [MzDock.Desk]::Visible($bar))
    [IO.File]::WriteAllText($cfg, $text.Replace('hide_taskbar yes', 'hide_taskbar no'))
    $wm = StartMozaic
    Check 'the next start brings it back when it should be visible' (WaitFor { [MzDock.Desk]::Visible($bar) } 10)

    # The message loop of an open menu used to keep the process alive until the exit watchdog killed it.
    Write-Host 'Leaving while a menu is open:'
    WaitFor { try { @((Ask get_dock).docks[0].icons).Count -ge 2 } catch { $false } } 10 | Out-Null
    MouseAt apps (Ask get_dock).docks[0].icons[1].rect 0x204, 0x205
    Check 'menu of a program in the dock' (WaitFor { [MzDock.Desk]::MenuOpen($wm) } 3)
    Cmd 'exit'
    Check 'the process ends at once' (WaitFor { -not (Get-Process -Id $wm -ErrorAction SilentlyContinue) } 3)
    [IO.File]::WriteAllText($cfg, $text)
    $wm = StartMozaic ''
    $own = { (Ask get_dock).docks[0].tray_icons | Where-Object tip -eq 'Mozaic' }
    Check "Mozaic's own icon is in the dock" (WaitFor { try { [bool](& $own) } catch { $false } } 10)
    MouseAt tray (& $own).rect 0x204, 0x205
    Check 'its menu opens' (WaitFor { [MzDock.Desk]::MenuOpen($wm) } 3)
    Cmd 'exit'
    Check 'the process ends at once' (WaitFor { -not (Get-Process -Id $wm -ErrorAction SilentlyContinue) } 3)
    Check 'the taskbar is back' ([MzDock.Desk]::Visible($bar))
    Check 'nothing went wrong in the log' (-not @(Get-Content (Join-Path $data 'mozaic.log') | Where-Object { $_ -match ' (ERR|WRN) ' }).Count) ((Get-Content (Join-Path $data 'mozaic.log') | Where-Object { $_ -match ' (ERR|WRN) ' } | Select-Object -Unique) -join '; ')
}
finally {
    foreach ($id in $script:pids) { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue }
    [MzDock.Desk]::Close()
}
Write-Host ''
Write-Host "$script:pass passed, $script:fail failed" -ForegroundColor $(if ($script:fail) { 'Red' } else { 'Green' })
exit $script:fail

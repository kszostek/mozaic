<#
  Tests the neumorphic skin: which windows are raised and recessed, what lies above what, switching the skin while
  Mozaic runs, and that it costs nothing while nothing happens.

  Nothing of it touches your desktop: like dock-test.ps1 it runs on a separate, invisible desktop.

  Usage:  powershell -ExecutionPolicy Bypass -File tests\skin-test.ps1 [-Configuration Debug] [-Published] [-Bin <folder>] [-Pictures <folder>]
  -Pictures saves what Mozaic draws, with stand-ins for the windows of other programs.
#>
param([string]$Configuration = 'Debug', [switch]$Published, [string]$Bin, [string]$Pictures)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$exe = Join-Path $root "src\Mozaic\bin\$Configuration\net10.0-windows\Mozaic.exe"
$msg = Join-Path $root "src\MozaicMsg\bin\$Configuration\net10.0-windows\mozaic-msg.exe"
if ($Published) { $Bin = Join-Path $root 'publish' }
if ($Bin) { $exe = Join-Path $Bin 'Mozaic.exe'; $msg = Join-Path $Bin 'mozaic-msg.exe' }
if (-not (Test-Path $exe) -or -not (Test-Path $msg)) { throw "Build first: dotnet build -c $Configuration" }

. (Join-Path $PSScriptRoot 'HiddenDesktop.ps1')

$script:fail = 0; $script:pass = 0
function Check([string]$name, [bool]$ok, [string]$detail = '') {
    if ($ok) { $script:pass++; Write-Host "  PASS  $name" -ForegroundColor Green }
    else { $script:fail++; Write-Host "  FAIL  $name  $detail" -ForegroundColor Red }
}
function Ask([string]$type, [string]$payload = '') {
    $o = if ($payload) { & $msg --instance skintest -r -t $type $payload } else { & $msg --instance skintest -r -t $type }
    if ($o) { $o | Out-String | ConvertFrom-Json }
}
function Cmd([string]$c) { & $msg --instance skintest -r $c | Out-Null }
function WaitFor([scriptblock]$what, [int]$seconds = 5) {
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) { if (& $what) { return $true }; Start-Sleep -Milliseconds 100 }
    return $false
}
# The heights of the plates once they stopped moving, e.g. "1,-1,-1" (sorted, the raised one first).
function Heights { $p = @((Ask get_skin).plates); if ($p | Where-Object moving) { 'moving' } else { ($p | ForEach-Object { $_.height } | Sort-Object -Descending) -join ',' } }
function Raised { @((Ask get_skin).plates | Where-Object { $_.goal -eq 1 })[0].title }
function Order { @((Ask get_skin).order) -join ' ' }
function Text { (Ask get_skin) | ConvertTo-Json -Compress -Depth 5 }
function Picture([string]$name) { if ($Pictures) { Start-Sleep -Milliseconds 400; Ask get_skin (Join-Path $Pictures "$name.png") | Out-Null } }
# Everything Mozaic puts around windows lies above the tiled windows, and the material behind them.
function Stacked { (Order) -match '^(floating )*((line|title|plate) )+(window ?)+(desk)?$' }

$tmp = Join-Path $env:TEMP 'mozaic-skin-test'
Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $tmp | Out-Null
if ($Pictures) { New-Item -ItemType Directory -Force $Pictures | Out-Null; $Pictures = (Resolve-Path $Pictures).Path }
$data = Join-Path $env:LOCALAPPDATA 'Mozaic\instances\skintest'
Remove-Item -Recurse -Force $data -ErrorAction SilentlyContinue
$cfg = Join-Path $tmp 'config'
$text = @'
skin neumorphism
titlebars yes
gaps inner 12
gaps outer 8
smart_gaps off
client.focused #4c7899 #285577 #ffffff #2e9ef4 #285577
neumorphism {
    theme light
}
bar {
    position top
    status_blocks "cpu memory datetime"
}
dock {
    hide_taskbar no
    pin "C:\Windows\System32\notepad.exe" "Notepad"
    pin "C:\Windows\explorer.exe" "Explorer"
    graphs cpu ram
}
'@
[IO.File]::WriteAllText($cfg, $text)

$script:pids = @()
[MzDock.Desk]::Open('MozaicSkinTest')
try {
    Write-Host 'Windows:'
    $wm = [MzDock.Desk]::Start("`"$exe`" --instance skintest --config `"$cfg`" --manage-only ^MZTEST --test-shell --no-hotkeys --no-tray --debug")
    $script:pids += $wm
    Check 'Mozaic answers' (WaitFor { try { (Ask get_skin).skin -eq 'neumorphism' } catch { $false } } 10)
    foreach ($n in 'A', 'B', 'C') {
        $script:pids += [MzDock.Desk]::Start("`"$exe`" --test-window `"MZTEST $n`"")
        WaitFor { @((Ask get_skin).plates | Where-Object title -eq "MZTEST $n").Count -eq 1 } | Out-Null
    }
    Check 'the active window is raised, the others are recessed' (WaitFor { (Heights) -eq '1,-1,-1' }) (Text)
    $s = Ask get_skin
    Check 'light colors, as the config says' ($s.theme -eq 'light' -and $s.background -eq '#e3e8ef' -and $s.accent -eq '#2e9ef4') "$($s.theme) $($s.background) $($s.accent)"
    Check 'only the active one has a line around it' (@($s.plates | Where-Object accent_line).Count -eq 1)
    Check 'every window lies inside of its plate' (-not @($s.plates | Where-Object { $_.opening.x -le $_.rect.x -or $_.opening.y -le $_.rect.y + 20 -or
        $_.opening.x + $_.opening.width -ge $_.rect.x + $_.rect.width -or $_.opening.y + $_.opening.height -ge $_.rect.y + $_.rect.height }).Count) (Text)
    Check 'the material covers the desktop' ($s.desks -eq 1)
    Check 'plates and titles lie above the windows' (WaitFor { Stacked }) (Order)
    Check 'but not above everything else' (-not (Ask get_skin).topmost)
    Picture 'light'

    Write-Host 'Moving the focus:'
    $before = Raised
    Cmd 'focus left'
    Check 'another window rises' (WaitFor { (Heights) -eq '1,-1,-1' -and (Raised) -ne $before }) (Text)
    Check 'and the order is kept' (WaitFor { Stacked }) (Order)
    foreach ($d in 'right', 'left', 'left', 'right', 'right') { Cmd "focus $d" }
    Check 'still not above everything else' (-not (Ask get_skin).topmost)
    Check 'also after quick changes' (WaitFor { (Heights) -eq '1,-1,-1' -and (Stacked) }) "$(Heights) $(Order)"

    Write-Host 'Layouts:'
    Cmd 'floating enable'
    Check 'a floating window has no plate and lies above the others' (WaitFor { @((Ask get_skin).plates).Count -eq 2 -and (Order) -like 'floating *' -and (Stacked) }) (Order)
    Cmd 'floating disable'
    Check 'and gets one again' (WaitFor { (Heights) -eq '1,-1,-1' }) (Text)
    Cmd 'fullscreen enable'
    Check 'nothing lies above a fullscreen window' (WaitFor { @((Ask get_skin).plates).Count -eq 0 }) (Text)
    Cmd 'fullscreen disable'
    Check 'the plates are back' (WaitFor { (Heights) -eq '1,-1,-1' -and (Stacked) }) (Text)
    Cmd 'layout tabbed'
    Check 'tabs share one plate' (WaitFor { (Heights) -eq '1' }) (Text)
    Picture 'tabs'
    Cmd 'layout splith'
    Check 'side by side again' (WaitFor { (Heights) -eq '1,-1,-1' }) (Text)
    Cmd 'workspace 2'
    Check 'an empty workspace shows no plates' (WaitFor { @((Ask get_skin).plates).Count -eq 0 }) (Text)
    Cmd 'workspace 1'
    Check 'they return with the windows' (WaitFor { (Heights) -eq '1,-1,-1' -and (Stacked) }) "$(Heights) $(Order)"

    Write-Host 'Switching:'
    Cmd 'skin dark'
    Check 'skin dark' (WaitFor { $s = Ask get_skin; $s.theme -eq 'dark' -and $s.background -eq '#2a2f38' }) (Text)
    WaitFor { (Heights) -eq '1,-1,-1' } | Out-Null
    Picture 'dark'
    Cmd 'skin toggle'
    Check 'the classic look has no plates and no material' (WaitFor { $s = Ask get_skin; $s.skin -eq 'classic' -and $s.desks -eq 0 -and @($s.plates).Count -eq 0 }) (Text)
    Picture 'classic'
    Cmd 'skin toggle'
    Check 'and back' (WaitFor { (Heights) -eq '1,-1,-1' -and (Stacked) }) "$(Heights) $(Order)"
    Cmd 'pause on'
    Check 'paused: the windows are left alone' (WaitFor { @((Ask get_skin).plates).Count -eq 0 }) (Text)
    Cmd 'pause off'
    Check 'resumed' (WaitFor { (Heights) -eq '1,-1,-1' }) (Text)
    [IO.File]::WriteAllText($cfg, $text.Replace('theme light', "background #d9cfe8`n    accent #8040c0`n    inactive flat`n    accent_line no`n    desk no`n    animation no`n    radius 28`n    bezel 14"))
    Cmd 'reload'
    Check 'options of the config' (WaitFor { $s = Ask get_skin; $s.background -eq '#d9cfe8' -and $s.accent -eq '#8040c0' -and $s.desks -eq 0 -and (Heights) -eq '1,0,0' -and -not @($s.plates | Where-Object accent_line).Count }) (Text)
    $s = Ask get_skin
    Check 'width of the frame' (-not @($s.plates | Where-Object { $_.opening.x - $_.rect.x -lt 14 }).Count) (Text)
    Picture 'options'

    Write-Host 'Cost:'
    Start-Sleep -Milliseconds 500
    $p = Get-Process -Id $wm; $t0 = $p.TotalProcessorTime.TotalMilliseconds
    Start-Sleep -Seconds 3
    $p.Refresh(); $used = $p.TotalProcessorTime.TotalMilliseconds - $t0
    # The bar and the graphs of the dock are redrawn once a second; the plates are not.
    Check 'next to nothing while nothing happens' ($used -lt 150) "$used ms in 3 s"
    Write-Host ("        {0:N0} ms of processor time in 3 s" -f $used)

    if ($Pictures) {
        Cmd 'skin light'
        Cmd 'cheatsheet show'; Picture 'cheatsheet'; Cmd 'cheatsheet hide'
        Cmd 'launcher commands'; Picture 'launcher'
    }

    Write-Host 'Leaving:'
    Cmd 'exit'
    Check 'the process ends' (WaitFor { -not (Get-Process -Id $wm -ErrorAction SilentlyContinue) } 9)
    $bad = @(Get-Content (Join-Path $data 'mozaic.log') | Where-Object { $_ -match ' (ERR|WRN) ' } | Select-Object -Unique)
    Check 'nothing went wrong in the log' ($bad.Count -eq 0) ($bad -join '; ')
}
finally {
    foreach ($id in $script:pids) { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue }
    [MzDock.Desk]::Close()
}
Write-Host ''
Write-Host "$script:pass passed, $script:fail failed" -ForegroundColor $(if ($script:fail) { 'Red' } else { 'Green' })
exit $script:fail

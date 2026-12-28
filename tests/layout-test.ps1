<#
  Tests undo and redo, the layout with a main window and the game mode.

  Nothing of it touches your desktop: like dock-test.ps1 it runs on a separate, invisible desktop.

  Usage:  powershell -ExecutionPolicy Bypass -File tests\layout-test.ps1 [-Configuration Debug] [-Published] [-Bin <folder>]
#>
param([string]$Configuration = 'Debug', [switch]$Published, [string]$Bin)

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
function Ask([string]$type) { $o = & $msg --instance layouttest -r -t $type; if ($o) { $o | Out-String | ConvertFrom-Json } }
function Cmd([string]$c) { & $msg --instance layouttest -r $c | Out-Null }
function WaitFor([scriptblock]$what, [int]$seconds = 5) {
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) { if (& $what) { return $true }; Start-Sleep -Milliseconds 80 }
    return $false
}
function Nodes($n) { $n; foreach ($c in @($n.nodes) + @($n.floating_nodes)) { if ($c) { Nodes $c } } }
function Workspace { @(Nodes (Ask get_tree) | Where-Object { $_.type -eq 'workspace' -and $_.visible })[0] }
function Win([string]$letter) { @(Nodes (Ask get_tree) | Where-Object { $_.type -eq 'window' -and $_.name -eq "MZTEST $letter" })[0] }
# The arrangement as text, e.g. "splith[A splitv[B C]]"; floating windows follow after "+".
function Shape($n) {
    if ($n.type -eq 'window') { return $n.name.Substring(7) }
    "$($n.layout)[$((@($n.nodes) | Where-Object { $_ } | ForEach-Object { Shape $_ }) -join ' ')]"
}
function Now { $w = Workspace; $f = @($w.floating_nodes | Where-Object { $_ } | ForEach-Object { Shape $_ }) -join ' '; (Shape $w) + $(if ($f) { " + $f" }) }
# Windows lie where the tree says: nothing is only undone on paper.
function InPlace {
    foreach ($w in @(Nodes (Workspace) | Where-Object { $_.type -eq 'window' })) {
        $r = [MzDock.Desk]::Rect($w.window) -split ',' | ForEach-Object { [int]$_ }
        if ([Math]::Abs(($r[0] + $r[2]) / 2 - $w.rect.x - $w.rect.width / 2) -gt 12 -or [Math]::Abs($r[2] - $r[0] - $w.rect.width) -gt 24) { return $false }
    }
    $true
}

$tmp = Join-Path $env:TEMP 'mozaic-layout-test'
Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $tmp | Out-Null
$data = Join-Path $env:LOCALAPPDATA 'Mozaic\instances\layouttest'
Remove-Item -Recurse -Force $data -ErrorAction SilentlyContinue
$cfg = Join-Path $tmp 'config'
$text = @'
titlebars no
gaps inner 8
smart_gaps off
main_layout center 50
main_new_windows column
bar {
    position top
    status_blocks "cpu memory datetime"
}
game_mode {
    game "Mozaic.exe"
}
'@
[IO.File]::WriteAllText($cfg, $text)

$script:pids = @()
function Open([string]$letter) {
    $id = [MzDock.Desk]::Start("`"$exe`" --test-window `"MZTEST $letter`"")
    $script:pids += $id
    WaitFor { Win $letter } | Out-Null
    $id
}
[MzDock.Desk]::Open('MozaicLayoutTest')
try {
    Write-Host 'Undo and redo:'
    $start = "`"$exe`" --instance layouttest --config `"$cfg`" --manage-only ^MZTEST --test-shell --no-hotkeys --no-tray --debug"
    $wm = [MzDock.Desk]::Start($start); $script:pids += $wm
    Check 'Mozaic answers' (WaitFor { try { (Ask get_game_mode).auto } catch { $false } } 10)
    foreach ($n in 'A', 'B', 'C') { Open $n | Out-Null }
    $first = Now
    Check 'three windows' ($first -eq 'splith[A B C]') $first
    Cmd 'move left'; $second = Now
    Cmd 'split v; move left'; $third = Now
    Cmd 'resize grow width 10 ppt'; $width = (Win 'C').rect.width
    Cmd 'floating enable'; $floating = Now
    Check 'four changes' ($second -ne $first -and $floating -like '*+ C') "$second / $third / $floating"
    Cmd 'undo'
    Check 'back in the layout, with its size' ((Now) -eq $third -and [Math]::Abs((Win 'C').rect.width - $width) -le 2) "$(Now) $((Win 'C').rect.width) instead of $width"
    Cmd 'undo'
    Check 'the old size' ((Win 'C').rect.width -lt $width) "$((Win 'C').rect.width)"
    foreach ($i in 1..3) { Cmd 'undo' }
    Check 'and the first arrangement' ((Now) -eq $first) (Now)
    Check 'the windows are really there' (WaitFor { InPlace })
    Cmd 'undo'
    Check 'nothing before that' ((Now) -eq $first) (Now)
    foreach ($i in 1..5) { Cmd 'redo' }
    Check 'everything again' ((Now) -eq $floating) (Now)
    foreach ($i in 1..5) { Cmd 'undo' }
    Cmd 'move scratchpad'
    Check 'hidden in the scratchpad' (WaitFor { (Now) -eq 'splith[A B]' -and -not [MzDock.Desk]::Visible((Win 'C').window) }) (Now)
    Cmd 'undo'
    Check 'and back where it was' (WaitFor { (Now) -eq $first -and [MzDock.Desk]::Visible((Win 'C').window) }) (Now)
    Cmd 'move container to workspace 5'
    Cmd 'undo'
    Check 'also from another workspace' (WaitFor { (Now) -eq $first -and [MzDock.Desk]::Visible((Win 'C').window) }) (Now)

    Write-Host 'Main window:'
    $area = (Workspace).rect
    Cmd 'layout main'
    $w = Workspace
    Check 'switched on' $w.main_layout
    $main = @(Nodes $w | Where-Object id -eq $w.main_window)[0]
    Check 'the active window is the large one, in the middle' ($main.name -eq 'MZTEST C' -and [Math]::Abs($main.rect.x + $main.rect.width / 2 - $area.x - $area.width / 2) -le 12) "$($main.name) $($main.rect.x) $($main.rect.width)"
    Check 'half as wide as the screen' ([Math]::Abs($main.rect.width - $area.width / 2) -le 16) "$($main.rect.width) of $($area.width)"
    Check 'the windows are really there' (WaitFor { InPlace })
    foreach ($n in 'D', 'E') { Open $n | Out-Null }
    $w = Workspace
    Check 'new windows go to the columns, two on each side' (@($w.main_left).Count -eq 2 -and @($w.main_right).Count -eq 2 -and $w.main_window -eq $main.id) (Now)
    Cmd 'swap main'
    Check 'the active one becomes the main window' ((Workspace).main_window -eq (Win 'E').id) (Now)
    Cmd 'resize grow width 10 ppt'
    $e = (Win 'E').rect
    Check 'wider and still in the middle' ($e.width -gt $main.rect.width + 100 -and [Math]::Abs($e.x + $e.width / 2 - $area.x - $area.width / 2) -le 12) "$($e.x) $($e.width)"
    Cmd 'kill'
    Check 'closed: another window takes its place' (WaitFor { $w = Workspace; -not (Win 'E') -and @(Nodes $w | Where-Object id -eq $w.main_window).Count -eq 1 }) (Now)
    [IO.File]::WriteAllText($cfg, $text.Replace('main_layout center 50', 'main_layout left 60'))
    Cmd 'reload'
    Check 'the main window on the left' (WaitFor { $w = Workspace; $m = @(Nodes $w | Where-Object id -eq $w.main_window)[0]; [Math]::Abs($m.rect.x - $area.x) -le 12 -and @($w.main_left).Count -eq 0 }) (Now)
    $layout = Now; $mainName = @(Nodes (Workspace) | Where-Object id -eq (Workspace).main_window)[0].name
    Cmd 'layout main toggle'
    Check 'switched off' (-not (Workspace).main_layout)
    Cmd 'undo'
    Check 'and on again with undo' ((Workspace).main_layout -and (Now) -eq $layout) (Now)

    Write-Host 'Game mode:'
    Cmd 'game_mode auto'
    $g = Ask get_game_mode
    Check 'a window that does not cover the screen is no game' (-not $g.active -and $g.shortcuts -and $g.graphs) ($g | ConvertTo-Json -Compress)
    Cmd 'fullscreen enable'
    Check 'a program of the list in fullscreen: everything pauses' (WaitFor { $g = Ask get_game_mode; $g.active -and $g.reason -eq 'config' -and -not $g.shortcuts -and -not $g.mouse_hook -and -not $g.graphs -and -not $g.animations }) ((Ask get_game_mode) | ConvertTo-Json -Compress)
    Cmd 'game_mode toggle'
    Check 'the shortcut switches it off' (-not (Ask get_game_mode).active)
    Start-Sleep -Milliseconds 600
    Check 'and it stays off for this game' (-not (Ask get_game_mode).active)
    Cmd 'game_mode auto'
    Check 'on again' (Ask get_game_mode).active
    [IO.File]::WriteAllText($cfg, $text.Replace('game "Mozaic.exe"', "game `"Mozaic.exe`"`n    pause graphs"))
    Cmd 'reload'
    Check 'only what the config wants' (WaitFor { $g = Ask get_game_mode; $g.active -and $g.shortcuts -and $g.mouse_hook -and $g.animations -and -not $g.graphs }) ((Ask get_game_mode) | ConvertTo-Json -Compress)
    Cmd 'fullscreen disable'
    Check 'the game is over: everything returns' (WaitFor { $g = Ask get_game_mode; -not $g.active -and $g.graphs }) ((Ask get_game_mode) | ConvertTo-Json -Compress)
    [IO.File]::WriteAllText($cfg, $text.Replace('game "Mozaic.exe"', 'not_game "Mozaic.exe"'))
    Cmd 'reload'; Cmd 'fullscreen enable'; Start-Sleep -Milliseconds 500; Cmd 'game_mode auto'
    Check 'never a game' (-not (Ask get_game_mode).active)
    Cmd 'fullscreen disable'
    Cmd 'game_mode on'
    Check 'by hand, without a game' (Ask get_game_mode).active
    Cmd 'game_mode off'
    Check 'and off' (-not (Ask get_game_mode).active)

    Write-Host 'Starting again:'
    [IO.File]::WriteAllText($cfg, $text.Replace('main_layout center 50', 'main_layout left 60'))
    Cmd 'reload'
    $layout = Now
    Cmd 'exit'
    Check 'the process ends' (WaitFor { -not (Get-Process -Id $wm -ErrorAction SilentlyContinue) } 9)
    $log = @(Get-Content (Join-Path $data 'mozaic.log'))
    $wm = [MzDock.Desk]::Start($start); $script:pids += $wm
    Check 'the main layout is remembered' (WaitFor { try { $w = Workspace; $w.main_layout -and (Now) -eq $layout -and @(Nodes $w | Where-Object id -eq $w.main_window)[0].name -eq $mainName } catch { $false } } 10) "$(Now) instead of $layout"
    Cmd 'exit'
    Check 'the process ends' (WaitFor { -not (Get-Process -Id $wm -ErrorAction SilentlyContinue) } 9)
    $log += @(Get-Content (Join-Path $data 'mozaic.log'))
    $bad = @($log | Where-Object { $_ -match ' (ERR|WRN) ' } | Select-Object -Unique)
    Check 'nothing went wrong in the log' ($bad.Count -eq 0) ($bad -join '; ')
}
finally {
    foreach ($id in $script:pids) { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue }
    [MzDock.Desk]::Close()
}
Write-Host ''
Write-Host "$script:pass passed, $script:fail failed" -ForegroundColor $(if ($script:fail) { 'Red' } else { 'Green' })
exit $script:fail

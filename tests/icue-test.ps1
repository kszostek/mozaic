<#
  Tests the lights of Corsair keyboards without a keyboard and without iCUE: with a stand-in for the iCUE SDK library
  (IcueMock.cpp, compiled first; needs the C++ build tools). Runs on a separate, invisible desktop.
  Key presses are simulated (--test-keys); input-test.ps1 checks the lights with real ones.

  Usage:  powershell -ExecutionPolicy Bypass -File tests\icue-test.ps1 [-Bin <folder with Mozaic.exe and mozaic-msg.exe>]
#>
param([string]$Bin)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$exe = Join-Path $root 'src\Mozaic\bin\Debug\net10.0-windows\Mozaic.exe'
$msg = Join-Path $root 'src\MozaicMsg\bin\Debug\net10.0-windows\mozaic-msg.exe'
if ($Bin) { $exe = Join-Path $Bin 'Mozaic.exe'; $msg = Join-Path $Bin 'mozaic-msg.exe' }
if (-not (Test-Path $exe) -or -not (Test-Path $msg)) { throw 'Build first: dotnet build' }
. (Join-Path $PSScriptRoot 'HiddenDesktop.ps1')
. (Join-Path $PSScriptRoot 'IcueMock.ps1')

$script:fail = 0; $script:pass = 0
function Check([string]$name, [bool]$ok, [string]$detail = '') {
    if ($ok) { $script:pass++; Write-Host "  PASS  $name" -ForegroundColor Green }
    else { $script:fail++; Write-Host "  FAIL  $name  $detail" -ForegroundColor Red }
}
function State { $o = & $msg --instance icuetest -r -t get_keyboard_lights; if ($o) { $o | Out-String | ConvertFrom-Json } }
function Cmd([string]$c) { & $msg --instance icuetest -r $c | Out-Null; Start-Sleep -Milliseconds 300 }
function Key([string]$vk, [string]$state) { & $msg --instance icuetest -r "test_key $vk $state" | Out-Null; Start-Sleep -Milliseconds 60 }
function WaitFor([scriptblock]$what, [int]$seconds = 5) {
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) { if (& $what) { return $true }; Start-Sleep -Milliseconds 100 }
    return $false
}
function Lights([string]$value) { [IO.File]::WriteAllText($cfg, "keyboard_lights $value`n$config") }
function Leds { Get-IcueLeds $tmp }
function Shining { $l = Leds; $l -and $l[47] -eq $focus }
function Unlit { $l = Leds; -not $l -or -not @($l.Values | Where-Object { $_ -notlike '*00' }).Count }

$tmp = Join-Path $env:TEMP 'mozaic-icue-test'
if (Test-Path $tmp) { Remove-Item -Recurse -Force $tmp }
$build = Join-Path $tmp 'build'
if (-not (Build-IcueMock $build)) { Write-Host 'skipped: no C++ build tools'; exit 0 }
$cfg = Join-Path $tmp 'config'
$config = @'
set $mod Alt
dock off
bindsym $mod+h focus left
bindsym $mod+1 workspace 1
bindsym $mod+Return exec notepad
bindsym $mod+KP_Add gaps inner current plus 5
bindsym $mod+Shift+q kill
'@
$focus = '0C3EFFFF'; $held = '328FFFFF'
Lights 'mod cheatsheet'
$mozaic = 0
[MzDock.Desk]::Open('MozaicIcueTest')
try {
    $mozaic = [MzDock.Desk]::Start("`"$exe`" --instance icuetest --config `"$cfg`" --manage-only ^MZTEST --no-hotkeys --no-tray --test-keys --debug")
    Check 'without the library nothing happens' (WaitFor { try { (State).state -eq 'no_library' } catch { $false } } 10) (State | ConvertTo-Json -Compress)

    Set-IcueMock $tmp 'absent'
    Copy-Item (Join-Path $build 'iCUESDK.x64_mock.dll') $tmp
    Cmd reload
    Check 'an added library is found by reload; iCUE does not run' (WaitFor { (State).state -eq 'no_icue' }) (State | ConvertTo-Json -Compress)
    Set-IcueMock $tmp 'refused'
    Check 'control switched off in iCUE' (WaitFor { (State).state -eq 'refused' }) (State | ConvertTo-Json -Compress)
    Set-IcueMock $tmp 'nokeyboard'
    Check 'connected, no keyboard' (WaitFor { (State).state -eq 'no_keyboard' }) (State | ConvertTo-Json -Compress)
    Set-IcueMock $tmp 'connected'
    Check 'the keyboard is found' (WaitFor { (State).state -eq 'connected' }) (State | ConvertTo-Json -Compress)
    $s = State
    Check 'its name and the version of iCUE' (@($s.keyboards)[0] -eq 'MOCK RGB' -and $s.icue -eq '5.45.71') ($s | ConvertTo-Json -Compress)
    Check 'the keyboard is left alone' (-not (Leds))

    Cmd 'cheatsheet show'
    Check 'the cheat sheet lights the keys' (WaitFor { Shining }) "$((Leds)[47])"
    $l = Leds
    Check 'other keys are off' ($l[30] -eq '000000FF' -and $l[65537] -eq '000000FF') "$($l[30]) $($l[65537])"
    Check 'Enter also on the keypad, keypad +' ($l[54] -ne '000000FF' -and $l[54] -eq $l[120] -and $l[112] -ne '000000FF')
    Check 'the held modifier' ($l[70] -ne '000000FF' -and $l[72] -eq '000000FF' -and $l[55] -eq '000000FF')
    Check 'the logo keeps its color' (-not $l.ContainsKey(0x30001))
    Check 'lit = sent' ((State).lit -eq @($l.Values | Where-Object { $_ -ne '000000FF' }).Count) "$((State).lit)"
    Cmd 'cheatsheet hide'
    Check 'hidden: the lighting of iCUE again' (WaitFor { Unlit })

    # $mod: simulated keys are not really down, so Mozaic takes them for released (as after the lock screen) within 0.5 s.
    Key A4 down; $l = Leds; Key A4 up
    Check '$mod lights the keys' ($l[47] -eq $focus -and $l[29] -eq '000000FF' -and $l[70] -eq $held) "$($l[47]) $($l[29]) $($l[70])"
    Start-Sleep -Milliseconds 100
    Check '$mod released' (Unlit)
    Key A4 down; Key A0 down; $l = Leds; Key A0 up; $back = Leds; Key A4 up
    Check '$mod+Shift: the other layer' ($l[47] -eq '000000FF' -and $l[29] -like 'FF*FF' -and $l[55] -eq $held) "$($l[47]) $($l[29]) $($l[55])"
    Check 'Shift released: back to the first' ($back[47] -eq $focus -and $back[29] -eq '000000FF' -and $back[55] -eq '000000FF')
    $n = (Get-IcueLog $tmp).Count
    Key A5 down; Key A5 up
    Check 'AltGr is not $mod' ((Get-IcueLog $tmp).Count -eq $n)
    Key A4 down; Cmd reload
    Check 'released on the lock screen or during a reload: not stuck' (WaitFor { Unlit } 2)

    Cmd 'cheatsheet show'
    Set-IcueMock $tmp 'nokeyboard'; WaitFor { (State).state -eq 'no_keyboard' } | Out-Null
    $n = (Get-IcueLog $tmp).Count
    Set-IcueMock $tmp 'connected'
    Check 'a keyboard plugged in again gets the colors' ((WaitFor { (Get-IcueLog $tmp).Count -gt $n -and (Get-IcueLog $tmp)[-1] -like 'set *' }) -and (Shining))
    Set-IcueMock $tmp 'absent'; WaitFor { (State).state -eq 'no_icue' } | Out-Null
    $n = (Get-IcueLog $tmp).Count
    Set-IcueMock $tmp 'connected'
    Check 'iCUE started again gets them too' ((WaitFor { (Get-IcueLog $tmp).Count -gt $n -and (Get-IcueLog $tmp)[-1] -like 'set *' }) -and (Shining))
    Cmd pause
    Check 'paused: no lights' (WaitFor { Unlit })
    Cmd pause

    Lights 'mod'; Cmd reload; Cmd 'cheatsheet show'
    Check 'only for $mod: not with the cheat sheet' (Unlit)
    Cmd 'cheatsheet hide'
    Lights 'cheatsheet'; Cmd reload; $n = (Get-IcueLog $tmp).Count; Key A4 down; Key A4 up
    Check 'only for the cheat sheet: not with $mod' ((Get-IcueLog $tmp).Count -eq $n)
    Lights 'off'; Cmd reload
    Check 'off: disconnected' ((WaitFor { (Get-IcueLog $tmp)[-1] -eq 'disconnect' }) -and (State).state -eq 'off') (State | ConvertTo-Json -Compress)
    Lights 'cheatsheet'; Cmd reload
    Check 'on again' (WaitFor { (State).state -eq 'connected' }) (State | ConvertTo-Json -Compress)

    Cmd 'cheatsheet show'; WaitFor { Shining } | Out-Null
    $sw = [Diagnostics.Stopwatch]::StartNew()
    & $msg --instance icuetest exit 2>$null | Out-Null
    $gone = WaitFor { -not (Get-Process -Id $mozaic -ErrorAction SilentlyContinue) } 10
    Check 'exit while they shine: cleared, disconnected, ended at once' ($gone -and $sw.ElapsedMilliseconds -lt 3000 -and (Unlit) -and (Get-IcueLog $tmp)[-1] -eq 'disconnect') "$($sw.ElapsedMilliseconds) ms"
}
finally {
    if ($mozaic -and (Get-Process -Id $mozaic -ErrorAction SilentlyContinue)) { Stop-Process -Id $mozaic -Force }
    [MzDock.Desk]::Close()
    Write-Host "$($script:pass) passed, $($script:fail) failed"
}
exit $script:fail

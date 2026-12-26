# Functions for tests with the stand-in for the iCUE SDK library (IcueMock.cpp). Dot-source this file.

# Compiles the library into $folder. False when there are no C++ build tools.
function Build-IcueMock([string]$folder) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path $vswhere)) { return $false }
    $vs = & $vswhere -latest -prerelease -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (-not $vs) { return $false }
    New-Item -ItemType Directory -Force $folder | Out-Null
    $cmd = Join-Path $folder 'build.cmd'
    @('@echo off', "set PATH=$(Split-Path $vswhere);%PATH%", "call `"$vs\VC\Auxiliary\Build\vcvars64.bat`" >nul", "cd /d `"$folder`"",
        "cl /nologo /LD /MT /EHsc /W3 /DWIN32_LEAN_AND_MEAN `"$PSScriptRoot\IcueMock.cpp`" /Fe:iCUESDK.x64_mock.dll") | Set-Content -Encoding Default $cmd
    $out = & "$env:SystemRoot\System32\cmd.exe" /c $cmd
    if ($LASTEXITCODE -ne 0) { throw "IcueMock.cpp: $($out -join "`n")" }
    return $true
}

# What iCUE does from now on: absent, refused, nokeyboard, connected.
function Set-IcueMock([string]$folder, [string]$state) { [IO.File]::WriteAllText((Join-Path $folder 'icue-mock.txt'), $state) }

function Get-IcueLog([string]$folder) {
    $f = Join-Path $folder 'icue-mock.log'
    if (Test-Path $f) { @(Get-Content $f) } else { @() }
}

# The LEDs as they are now: id -> RRGGBBAA, $null when nothing was sent yet.
function Get-IcueLeds([string]$folder) {
    $line = Get-IcueLog $folder | Where-Object { $_ -like 'set *' } | Select-Object -Last 1
    if (-not $line) { return $null }
    $leds = @{}
    foreach ($p in $line.Substring(4) -split ' ') { $id, $color = $p -split '='; $leds[[int]$id] = $color }
    $leds
}

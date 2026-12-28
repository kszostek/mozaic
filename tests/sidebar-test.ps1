<#
  Tests the side column: its place beside the windows, the calendar, the events of the selected day (from a calendar
  made here, as a file and from a small web server on this computer) and what it costs.

  Nothing of it touches your desktop: like dock-test.ps1 it runs on a separate, invisible desktop.

  Usage:  powershell -ExecutionPolicy Bypass -File tests\sidebar-test.ps1 [-Configuration Debug] [-Published] [-Bin <folder>]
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
Add-Type -AssemblyName System.Security

$script:fail = 0; $script:pass = 0
function Check([string]$name, [bool]$ok, [string]$detail = '') {
    if ($ok) { $script:pass++; Write-Host "  PASS  $name" -ForegroundColor Green }
    else { $script:fail++; Write-Host "  FAIL  $name  $detail" -ForegroundColor Red }
}
function Ask([string]$type) { $o = & $msg --instance sidetest -r -t $type; if ($o) { $o | Out-String | ConvertFrom-Json } }
function Cmd([string]$c) { & $msg --instance sidetest -r $c | Out-Null }
function WaitFor([scriptblock]$what, [int]$seconds = 5) {
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) { if (& $what) { return $true }; Start-Sleep -Milliseconds 80 }
    return $false
}
function Text { (Ask get_sidebar) | ConvertTo-Json -Compress -Depth 6 }
function Column { @((Ask get_sidebar).columns)[0] }
function Panel([string]$name) { @((Column).panels | Where-Object name -eq $name)[0] }
function Events { @((Column).events | ForEach-Object { $_.title }) -join '|' }
function Nodes($n) { $n; foreach ($c in @($n.nodes) + @($n.floating_nodes)) { if ($c) { Nodes $c } } }
function Windows { @(Nodes (Ask get_tree) | Where-Object type -eq 'window') }
# Left and right edge of all windows, as the tree says.
function Edges { $w = Windows; @(($w | ForEach-Object { $_.rect.x } | Measure-Object -Minimum).Minimum, ($w | ForEach-Object { $_.rect.x + $_.rect.width } | Measure-Object -Maximum).Maximum) }
function Click([string]$panel, [int]$x, [int]$y, [int]$message = 0x201) {
    $p = Panel $panel; $r = [MzDock.Desk]::Rect($p.handle) -split ',' | ForEach-Object { [int]$_ }
    [MzDock.Desk]::Post($p.handle, $message, 1, (($y - $r[1]) -shl 16) -bor (($x - $r[0]) -band 0xFFFF))
}
# The list of calendars the way the settings app writes it.
function SaveCalendars($list) {
    $json = ConvertTo-Json @($list) -Compress
    if ($json[0] -ne '[') { $json = "[$json]" }
    $secret = [Security.Cryptography.ProtectedData]::Protect([Text.Encoding]::UTF8.GetBytes($json), $null, 'CurrentUser')
    [IO.File]::WriteAllBytes((Join-Path $data 'calendars.dat'), $secret)
}

# The Google account the way the settings app writes it, with the server of this test in the place of Google.
function SaveGoogle {
    $json = ConvertTo-Json -Compress @{ client_id = 'the-client'; client_secret = 'top-secret-1'; refresh_token = 'top-secret-2'; off = @('off@example.test'); server = "http://localhost:$port"
        scope = 'https://www.googleapis.com/auth/calendar.readonly https://www.googleapis.com/auth/tasks.readonly' }
    [IO.File]::WriteAllBytes((Join-Path $data 'google.dat'), [Security.Cryptography.ProtectedData]::Protect([Text.Encoding]::UTF8.GetBytes($json), $null, 'CurrentUser'))
}

$tmp = Join-Path $env:TEMP 'mozaic-sidebar-test'
Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $tmp | Out-Null
$data = Join-Path $env:LOCALAPPDATA 'Mozaic\instances\sidetest'
Remove-Item -Recurse -Force $data -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $data | Out-Null
$cfg = Join-Path $tmp 'config'
$text = @'
titlebars no
gaps inner 8
bar {
    position top
    status_blocks "cpu memory datetime"
}
sidebar {
    enabled yes
    position right
    width 320
    graphs cpu gpu ram net audio
    week_start monday
}
game_mode {
    game "Mozaic.exe"
}
'@
[IO.File]::WriteAllText($cfg, $text)
$ics = Join-Path $tmp 'private-name.ics'
$today = (Get-Date).Date
$d = $today.ToString('yyyyMMdd'); $next = $today.AddDays(1).ToString('yyyyMMdd')
$calendar = @"
BEGIN:VCALENDAR
VERSION:2.0
X-WR-CALNAME:Test
BEGIN:VEVENT
UID:1
DTSTART:${d}T090000
DTEND:${d}T093000
RRULE:FREQ=DAILY;COUNT=3
SUMMARY:Daily
END:VEVENT
BEGIN:VEVENT
UID:2
DTSTART;VALUE=DATE:$d
DTEND;VALUE=DATE:$next
SUMMARY:Whole day
END:VEVENT
BEGIN:VEVENT
UID:3
DTSTART:${d}T080000
DTEND:${d}T084500
SUMMARY:Early\, with a comma
LOCATION:Room 1
END:VEVENT
END:VCALENDAR
"@
[IO.File]::WriteAllText($ics, $calendar)

# A web server with the calendar, a redirection to it, a page that is no calendar, and nothing else.
$web = New-Object Net.HttpListener
$port = 0
foreach ($p in 49271..49290) { try { $web.Prefixes.Clear(); $web.Prefixes.Add("http://localhost:$p/"); $web.Start(); $port = $p; break } catch { $web = New-Object Net.HttpListener } }
if (-not $port) { throw 'no free port for the web server' }
$seen = [Collections.ArrayList]::Synchronized((New-Object Collections.ArrayList))
$google = [hashtable]::Synchronized(@{ hour = 0; revoked = $false; more = $false })
$server = [PowerShell]::Create().AddScript({
    param($web, $calendar, $seen, $google)
    $json = { param($o) $c.Response.ContentType = 'application/json'; ConvertTo-Json $o -Depth 8 -Compress }
    $problem = { param($code, $reason) $c.Response.StatusCode = $code; & $json @{ error = @{ code = $code; errors = @(@{ reason = $reason; message = 'x' }) } } }
    $day = (Get-Date).ToString('yyyy-MM-dd'); $dayAfter = (Get-Date).AddDays(1).ToString('yyyy-MM-dd'); $far = (Get-Date).Date.AddYears(3).AddHours(12)
    $offset = (Get-Date).ToString('zzz')
    while ($web.IsListening) {
        try { $c = $web.GetContext() } catch { break }
        [void]$seen.Add($c.Request.RawUrl)
        $text = ''
        switch -Wildcard ($c.Request.RawUrl) {
            '/me%40example.test/private-name/basic.ics*' { $text = $calendar.Replace('SUMMARY:Daily', 'SUMMARY:From the web') }
            '/moved' { $c.Response.Redirect('/me%40example.test/private-name/basic.ics?a=1') }
            '/page' { $text = '<html>Sign in</html>' }
            # Google, played: signs in, needs its key, lists the calendars on two pages.
            '/token' {
                $form = (New-Object IO.StreamReader $c.Request.InputStream).ReadToEnd()
                [void]$seen.Add("form $form")
                if ($google.revoked) { $c.Response.StatusCode = 400; $text = '{"error":"invalid_grant"}' }
                else { $google.hour++; $text = & $json @{ access_token = "hour-$($google.hour)"; expires_in = 3599; token_type = 'Bearer' } }
            }
            '/calendar/v3/users/me/calendarList*' {
                if ($c.Request.Headers['Authorization'] -ne "Bearer hour-$($google.hour)") { $text = & $problem 401 'authError' }
                elseif ($c.Request.RawUrl -notlike '*pageToken=*') {
                    $text = & $json @{ nextPageToken = 'p/2'; items = @(@{ id = 'pl#holiday@group.v.calendar.google.com'; summary = 'Holidays'; backgroundColor = '#16a765' }, @{ id = 'ghost'; summary = 'Ghost' }) }
                }
                else {
                    $items = @(@{ id = 'secret-person@example.test'; summary = 'secret-person@example.test'; primary = $true; backgroundColor = '#9fe1e7' }, @{ id = 'off@example.test'; summary = 'Switched off' })
                    if ($google.more) { $items += @{ id = 'new@example.test'; summary = 'New one' } }
                    $text = & $json @{ items = $items }
                }
            }
            '/calendar/v3/calendars/pl%23holiday%40group.v.calendar.google.com/events*' { $text = & $json @{ items = @(@{ status = 'confirmed'; summary = 'Holiday'; eventType = 'default'; start = @{ date = $day }; end = @{ date = $dayAfter } }) } }
            '/calendar/v3/calendars/secret-person%40example.test/events*' {
                $items = @(@{ status = 'confirmed'; summary = 'Lunch'; eventType = 'default'; start = @{ dateTime = "${day}T12:00:00$offset" }; end = @{ dateTime = "${day}T13:00:00$offset" } })
                if ([int]([regex]'timeMax=(\d{4})').Match($c.Request.RawUrl).Groups[1].Value -ge $far.Year) { $items += @{ status = 'confirmed'; summary = 'Far away'; eventType = 'default'; start = @{ dateTime = $far.ToString("yyyy-MM-dd'T'HH:mm:ss") + $offset }; end = @{ dateTime = $far.AddHours(1).ToString("yyyy-MM-dd'T'HH:mm:ss") + $offset } } }
                $text = & $json @{ items = $items }
            }
            '/calendar/v3/calendars/new%40example.test/events*' { $text = & $json @{ items = @(@{ status = 'confirmed'; summary = 'Brand new'; eventType = 'default'; start = @{ date = $day }; end = @{ date = $dayAfter } }) } }
            '/tasks/v1/users/@me/lists*' { $text = & $json @{ items = @(@{ id = 'list1'; title = 'My tasks' }) } }
            '/tasks/v1/lists/list1/tasks*' { $text = & $json @{ items = @(@{ title = 'Return the books'; status = 'needsAction'; due = "${day}T00:00:00.000Z" }) } }
            default { $c.Response.StatusCode = 404 }
        }
        $bytes = [Text.Encoding]::UTF8.GetBytes($text)
        $c.Response.OutputStream.Write($bytes, 0, $bytes.Length)
        $c.Response.Close()
    }
}).AddArgument($web).AddArgument($calendar).AddArgument($seen).AddArgument($google)
[void]$server.BeginInvoke()

$script:pids = @()
[MzDock.Desk]::Open('MozaicSideTest')
try {
    Write-Host 'Place:'
    $wm = [MzDock.Desk]::Start("`"$exe`" --instance sidetest --config `"$cfg`" --manage-only ^MZTEST --test-shell --no-hotkeys --no-tray --debug")
    $script:pids += $wm
    Check 'Mozaic answers' (WaitFor { try { (Ask get_sidebar).enabled } catch { $false } } 10)
    foreach ($n in 'A', 'B') { $script:pids += [MzDock.Desk]::Start("`"$exe`" --test-window `"MZTEST $n`"") }
    WaitFor { @(Windows).Count -eq 2 } | Out-Null
    $c = Column
    Check 'graphs, calendar and events, one below the other' ((@($c.panels | ForEach-Object name) -join ' ') -eq 'graphs calendar events' -and
        $c.panels[0].rect.y -lt $c.panels[1].rect.y -and $c.panels[1].rect.y -lt $c.panels[2].rect.y -and $c.visible) (Text)
    Check 'the chosen graphs' ((@($c.graphs) -join ' ') -eq 'cpu gpu ram net audio') "$($c.graphs)"
    $x = $c.panels[0].rect.x; $e = Edges
    Check 'on the right, beside the windows' ($e[1] -le $x -and $e[1] -gt $x - 60) "windows until $($e[1]), column from $x"
    Check 'on the screen' ([MzDock.Desk]::Visible($c.panels[1].handle))
    Cmd 'sidebar hide'
    Check 'hidden: the windows take the place' (WaitFor { @((Ask get_sidebar).columns).Count -eq 0 -and (Edges)[1] -gt $x + 200 }) (Text)
    Cmd 'sidebar toggle'
    Check 'back' (WaitFor { (Column).visible -and (Edges)[1] -le $x }) (Text)
    Cmd 'fullscreen enable'
    Check 'nothing above a fullscreen window' (WaitFor { -not (Column).visible }) (Text)
    Cmd 'fullscreen disable'
    Check 'back after it' (WaitFor { (Column).visible }) (Text)
    [IO.File]::WriteAllText($cfg, $text.Replace('position right', 'position left').Replace('width 320', "width 400`n    show calendar events"))
    Cmd 'reload'
    Check 'on the left, wider, without graphs' (WaitFor { $p = @((Column).panels); $p.Count -eq 2 -and $p[0].name -eq 'calendar' -and $p[0].rect.x -lt 60 -and (Edges)[0] -ge $p[0].rect.x + $p[0].rect.width }) "$(Edges) $(Text)"
    [IO.File]::WriteAllText($cfg, $text)
    Cmd 'reload'
    Check 'and to the right again' (WaitFor { @((Column).panels).Count -eq 3 -and (Panel 'calendar').rect.x -gt 1000 }) (Text)

    Write-Host 'Events:'
    $s = Ask get_sidebar
    Check 'no calendar yet' ($s.calendars -eq 0 -and $s.selected -eq $today.ToString('yyyy-MM-dd')) (Text)
    SaveCalendars @{ name = 'Test'; color = 0x33B679; address = $ics }
    Cmd 'sidebar refresh'
    Check 'what is there all day first, then in order' (WaitFor { (Events) -eq 'Whole day|Early, with a comma|Daily' }) (Text)
    Check 'the days with events are marked' (WaitFor { @((Ask get_sidebar).marked_days).Count -eq 3 }) (Text)
    Cmd 'sidebar day next'
    Check 'the next day' (WaitFor { (Events) -eq 'Daily' }) (Text)
    Cmd "sidebar day $($today.AddDays(5).ToString('yyyy-MM-dd'))"
    Check 'a day without events' (WaitFor { (Events) -eq '' -and (Ask get_sidebar).selected -eq $today.AddDays(5).ToString('yyyy-MM-dd') }) (Text)
    [IO.File]::WriteAllText($ics, $calendar.Replace('SUMMARY:Daily', 'SUMMARY:Changed'))
    Cmd 'sidebar day today'
    Cmd 'sidebar refresh'
    Check 'changes arrive' (WaitFor { (Events) -like '*Changed' }) (Text)
    SaveCalendars @(@{ name = 'Test'; color = 0x33B679; address = $ics }, @{ name = 'Gone'; color = 0xF4511E; address = (Join-Path $tmp 'gone.ics') })
    Cmd 'sidebar refresh'
    Check 'a calendar that cannot be read is named, the other one stays' (WaitFor { @((Ask get_sidebar).problems).Count -eq 1 -and (Events) -like 'Whole day*' }) (Text)
    Check 'the address is not in the answer' (-not ((Text) -match 'private-name|\.ics')) (Text)
    $many = @(1..12 | ForEach-Object {
        $f = Join-Path $tmp "many-$_.ics"
        [IO.File]::WriteAllText($f, $calendar.Replace('SUMMARY:Daily', "SUMMARY:Number $_"))
        @{ name = "Calendar $_"; color = $_; address = $f }
    })
    SaveCalendars $many
    Cmd 'sidebar refresh'
    Check 'twelve calendars at once' (WaitFor { $s = Ask get_sidebar; $s.calendars -eq 12 -and @($s.problems).Count -eq 0 -and @((Column).events).Count -eq 36 }) (Text)
    $mine = @((Column).events | Where-Object { $_.title -like 'Number *' })
    Check 'every event knows its calendar' ($mine.Count -eq 12 -and -not @($mine | Where-Object { $_.calendar -ne $_.title.Replace('Number', 'Calendar') }).Count) (Text)

    Write-Host 'Google account:'
    SaveCalendars @{ name = 'Test'; color = 0x33B679; address = $ics }
    SaveGoogle
    Cmd 'sidebar refresh'
    $all = 'Holiday|Return the books|Whole day|Early, with a comma|Changed|Lunch'
    Check 'everything in the account, with the tasks and the other calendars' (WaitFor { (@((Column).events | ForEach-Object title | Sort-Object) -join '|') -eq (@($all -split '\|' | Sort-Object) -join '|') } 8) (Text)
    $names = @{}; (Column).events | ForEach-Object { $names[$_.title] = $_.calendar }
    Check 'with the names of the calendars, never the e-mail address' ($names['Holiday'] -eq 'Holidays' -and $names['Lunch'] -and -not ((Text) -match 'example\.test|top-secret')) (Text)
    Check 'a calendar that only exists in the list is no problem' (@((Ask get_sidebar).problems).Count -eq 0) (Text)
    Check 'what is switched off is not even asked for' (-not ($seen -like '*off%40example.test*')) "$seen"
    $ready = (Ask get_sidebar).calendars
    $google.more = $true
    Cmd 'sidebar refresh'
    Check 'a new calendar in Google appears by itself' (WaitFor { (Events) -like '*Brand new*' -and (Ask get_sidebar).calendars -eq $ready + 1 }) (Text)
    $google.hour = 50
    Cmd 'sidebar refresh'
    Check 'a key that Google took back early is replaced' (WaitFor { $google.hour -eq 51 -and @((Ask get_sidebar).problems).Count -eq 0 -and (Events) -like '*Brand new*' }) "$($google.hour) $(Text)"
    Cmd "sidebar day $($today.AddYears(3).ToString('yyyy-MM-dd'))"
    Check 'years ahead: Google is asked for them' (WaitFor { (Events) -eq 'Far away' } 8) (Text)
    $asked = @($seen -like '*calendarList*').Count
    Start-Sleep -Milliseconds 700
    Check 'but only once' (@($seen -like '*calendarList*').Count -eq $asked) "$asked, then $(@($seen -like '*calendarList*').Count)"
    Cmd 'sidebar day today'
    $google.revoked = $true; $google.hour = 90
    Cmd 'sidebar refresh'
    Check 'signed out at Google: it says so, the events stay' (WaitFor { (@((Ask get_sidebar).problems) -join '') -like '*: SignIn' -and (Events) -like '*Lunch*' }) (Text)
    $kept = @(Get-ChildItem $data -Filter 'google*.dat')
    Check 'all of it is stored encrypted' ($kept.Count -ge 5 -and -not @($kept | Where-Object { [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($_.FullName)) -match 'top-secret|Lunch|example' }).Count) "$($kept.Name)"
    Remove-Item (Join-Path $data 'google.dat')
    Cmd 'sidebar refresh'
    Check 'disconnected: nothing of it is left' (WaitFor { (Events) -eq 'Whole day|Early, with a comma|Changed' -and -not @(Get-ChildItem $data -Filter 'google*.dat').Count }) (Text)

    Write-Host 'Addresses:'
    $at = "http://localhost:$port"
    SaveCalendars @{ name = 'Web'; color = 0x33B679; address = "$at/me%40example.test/private-name/basic.ics" }
    Cmd 'sidebar refresh'
    Check 'a calendar from a web server' (WaitFor { (Events) -like '*From the web' }) "$(Text) $seen"
    Check 'asked for exactly this address' ($seen -contains '/me%40example.test/private-name/basic.ics') "$seen"
    SaveCalendars @(@{ name = 'Moved'; color = 1; address = "$at/moved" }, @{ name = 'Page'; color = 2; address = "$at/page" }, @{ name = 'Gone'; color = 3; address = "$at/private-name/no.ics" }, @{ name = 'Wrong'; color = 4; address = 'private-name' })
    Cmd 'sidebar refresh'
    Check 'moved, no calendar, not there, no address' (WaitFor { $s = Ask get_sidebar; (Events) -like '*From the web' -and (@($s.problems) -join ', ') -eq 'Page: NoCalendar, Gone: NotFound, Wrong: BadAddress' }) (Text)
    $web.Stop()
    SaveCalendars @{ name = 'Moved'; color = 1; address = "$at/moved" }
    Cmd 'sidebar refresh'
    Check 'no connection: the events from the last time stay' (WaitFor { $s = Ask get_sidebar; (Events) -like '*From the web' -and (@($s.problems) -join ', ') -eq 'Moved: NoConnection' } 9) (Text)

    Write-Host 'Mouse:'
    $r = (Column).selected_day; $x = $r.x + [int]($r.width / 2); $y = $r.y + [int]($r.height / 2)
    $up = ($y - 2 * $r.height) -lt (Panel 'calendar').rect.y + 60
    Click 'calendar' $x ($y + $(if ($up) { $r.height } else { -$r.height }))
    $want = $today.AddDays($(if ($up) { 7 } else { -7 })).ToString('yyyy-MM-dd')
    Check 'a click selects a day' (WaitFor { (Ask get_sidebar).selected -eq $want }) "$((Ask get_sidebar).selected) instead of $want"
    Cmd 'sidebar day today'
    $month = (Ask get_sidebar).month
    [MzDock.Desk]::Post((Panel 'calendar').handle, 0x20A, (-120 -shl 16), 0)
    Check 'the wheel turns the months' (WaitFor { (Ask get_sidebar).month -eq $today.AddDays(1 - $today.Day).AddMonths(1).ToString('yyyy-MM') }) (Ask get_sidebar).month
    Cmd 'sidebar month previous'
    Check 'and the command turns back' ((Ask get_sidebar).month -eq $month) (Ask get_sidebar).month
    $p = (Panel 'events').rect
    Click 'events' ($p.x + 40) ($p.y + $p.height - 20) 0x205
    Check 'the right button opens a menu' (WaitFor { [MzDock.Desk]::MenuOpen($wm) })

    Write-Host 'Games and cost:'
    Cmd 'fullscreen enable'; Cmd 'game_mode auto'
    Check 'the graphs stand still during a game' (WaitFor { $g = Ask get_game_mode; $g.active -and -not $g.graphs }) ((Ask get_game_mode) | ConvertTo-Json -Compress)
    Cmd 'fullscreen disable'
    WaitFor { (Column).visible -and -not (Ask get_game_mode).active } | Out-Null
    Start-Sleep -Milliseconds 600
    $p = Get-Process -Id $wm; $t0 = $p.TotalProcessorTime.TotalMilliseconds
    Start-Sleep -Seconds 4
    $p.Refresh(); $used = $p.TotalProcessorTime.TotalMilliseconds - $t0
    Check 'little processor time' ($used -lt 400) "$used ms in 4 s"
    Write-Host ("        {0:N0} ms of processor time in 4 s" -f $used)

    Write-Host 'Leaving:'
    Cmd 'exit'
    Check 'the process ends' (WaitFor { -not (Get-Process -Id $wm -ErrorAction SilentlyContinue) } 9)
    $log = @(Get-Content (Join-Path $data 'mozaic.log'))
    $bad = @($log | Where-Object { $_ -match ' (ERR|WRN) ' -and $_ -notmatch 'Gone|Page|Wrong|Moved|Google account: SignIn|Google calendar \d+: NotFound' } | Select-Object -Unique)
    Check 'nothing went wrong in the log' ($bad.Count -eq 0) ($bad -join '; ')
    Check 'and no address is in it' (-not ($log -match 'private-name|gone\.ics|localhost|example\.test|top-secret|hour-')) "$($log -match 'private-name|gone\.ics|localhost|example\.test|top-secret|hour-')"
    $files = @(Get-ChildItem $data -Filter 'calendar*.dat')
    Check 'what is stored is encrypted' ($files.Count -ge 2 -and -not @($files | Where-Object { [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($_.FullName)) -match 'private-name|VCALENDAR|SUMMARY' }).Count) "$($files.Name)"
}
finally {
    foreach ($id in $script:pids) { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue }
    [MzDock.Desk]::Close()
    if ($web.IsListening) { $web.Stop() }
}
Write-Host ''
Write-Host "$script:pass passed, $script:fail failed" -ForegroundColor $(if ($script:fail) { 'Red' } else { 'Green' })
exit $script:fail

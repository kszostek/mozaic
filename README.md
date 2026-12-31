# Mozaic

An **i3-style tiling window manager for Windows 11**. It uses i3's tree model, commands and config
syntax — so your i3 muscle memory (and most of your i3 config) carries over — and adds what you want on
Windows: tiling with the mouse, a glass dock instead of the taskbar, a side column with graphs and your Google
Calendar, undo for the layout, a layout that survives restarts, a launcher, a neumorphic skin, and a settings app
with a live keyboard cheat sheet.

![Mozaic Settings – the shortcut guide](docs/images/settings-guide.png)

- **Mozaic.exe** – the window manager: native single exe (C# + NativeAOT, ~8 MB, no .NET runtime needed),
  pure Win32, no admin rights, per-monitor DPI aware, multi-monitor with hot-plug.
- **MozaicSettings.exe** – settings app (WPF, Windows 11 Fluent look, English/Polish) with the shortcut guide.
- **mozaic-msg.exe** – command-line control, the `i3-msg` equivalent.

| | |
|---|---|
| **Start** | [Quick start](#quick-start) · [Updating](#updating) · [Removing Mozaic](#removing-mozaic) · [What's new](CHANGELOG.md) |
| **Use** | [Keyboard shortcuts](#keyboard-shortcuts) · [Mouse](#mouse) · [Undo](#undo) · [One main window](#one-main-window) · [Dock](#dock) · [Side column and Google Calendar](#side-column) · [Game mode](#game-mode) |
| **Set up** | [Settings app](#settings-app) · [Neumorphic skin](#neumorphic-skin) · [Corsair keyboard](#shortcuts-on-the-keys-of-a-corsair-keyboard) · [Config file](#configuration) · [Commands](#commands) · [mozaic-msg](#mozaic-msg) |
| **Background** | [i3 semantics](#how-it-works-i3-semantics) · [Better than i3 on Windows](#better-than-i3-on-windows) · [Tips & limitations](#tips--limitations) · [Development](#development) · [Credits](#credits) |

## Quick start

Download `Mozaic-<version>-win-x64.zip` from [Releases](https://github.com/kszostek/mozaic/releases/latest), unpack
it anywhere, keeping the three programs together, and run `Mozaic.exe`. The exes are not code-signed, so SmartScreen
may ask once (*More info* → *Run anyway*).

On first start a commented default config is written to `%USERPROFILE%\.config\mozaic\config` and the
**guide** opens, showing every shortcut on a keyboard. Click Mozaic's icon in the notification area (on the dock) for the
settings; right-click it for the menu (pause tiling, game mode, reload, log, *Start with Windows*, exit).

If you remember only four shortcuts: hold `` Alt+` `` to see all of them, `Alt+d` starts a program, `Alt+u` takes back the
last change of the layout, and `Alt+Shift+x` exits Mozaic and puts your windows and the taskbar back.

`MozaicSettings.exe` runs on the .NET 10 Desktop Runtime (Windows offers to install it if missing);
`Mozaic.exe` and `mozaic-msg.exe` need nothing.

To build it yourself:

```powershell
.\build.ps1            # build, run unit tests, publish to .\publish
.\publish\Mozaic.exe   # start it (a tray icon appears, the guide opens)
```

Building needs the .NET 10 SDK and Visual Studio / Build Tools with *Desktop development with C++* (for
NativeAOT).

### Updating

Exit Mozaic (`$mod+Shift+x`), replace the three programs with those from the new zip and start `Mozaic.exe`. Your config,
layout and calendars stay. Your config file is not changed: what it does not mention gets the default, and the
[changelog](CHANGELOG.md) tells what is new and what to look out for.

### Removing Mozaic

1. If you connected a Google account: settings app → **Side column** → *Disconnect*. This gives the key back to Google.
2. Switch off *Start with Windows* in the menu of the tray icon, then choose *Exit*. Your windows return to where they
   were before Mozaic, and the Windows taskbar comes back.
3. Delete the three programs, `%USERPROFILE%\.config\mozaic` (your config) and `%LOCALAPPDATA%\Mozaic` (everything else
   Mozaic keeps). There is no installer and nothing else to remove.

## Keyboard shortcuts

`$mod` is **Alt** by default (see [Why Alt?](#why-alt-and-not-the-win-key)). These pictures are generated from
the default config — the guide in the settings app draws the same keyboard from *your* config.

![$mod layer](docs/images/keyboard-mod.png)

![$mod + Shift layer](docs/images/keyboard-mod-shift.png)

![Resize mode](docs/images/keyboard-resize.png)

Highlights: **hold `` $mod+` ``** to see this keyboard on screen (add Shift for the second layer; it disappears
when you let go) · `$mod+Enter` terminal · `$mod+d` launcher · `$mod+Shift+d` window switcher · `$mod+F1`
searchable list of all shortcuts and commands · `$mod+h/j/k/l` focus, add Shift to move · `$mod+1…0` workspaces ·
`$mod+b`/`$mod+v` split · `$mod+w`/`$mod+s`/`$mod+e` tabbed/stacked/split · `$mod+f` fullscreen ·
`$mod+Shift+space` floating · `$mod+o` previous window · `$mod+r` resize mode · `$mod+u` undo, add Shift to redo ·
`$mod+m` [main window](#one-main-window) · `$mod+c` [side column](#side-column) · `$mod+g` [game mode](#game-mode) ·
`$mod+Shift+c` reload · `$mod+Shift+x` exit Mozaic (`$mod+Shift+e` asks first).

The newer shortcuts (cheat sheet, exit, undo, main window, side column, game mode) work with older configs too: unless
your config binds those keys or already uses the same command elsewhere, Mozaic binds them by itself. The config written
by version 0.1.0 has `` $mod+` `` for the previous window; [this](CHANGELOG.md) is how to get the cheat sheet there.

### Mouse

- **Drag a tiled window by its title bar** onto another window: near an edge it is placed next to that window (a
  translucent preview shows where), in the middle the two swap. Drop it on an empty monitor to move it there.
- **Drag the edge of a tiled window** to resize the split — the neighbour shrinks accordingly.
- **`$mod` + left-drag** moves any window, **`$mod` + right-drag** resizes it (tiled windows: live resize).
- Bar: click a workspace to switch, scroll to cycle. Tabs: click to focus, middle-click to close, scroll to switch.

### Undo

`$mod+u` takes back the last change of the layout: a move, a split, a new size, another layout, a window sent to another
workspace or to the scratchpad. `$mod+Shift+u` brings it back. The last 50 steps are kept, also those made with the mouse;
resizing with a held key counts as one step. Windows opened in the meantime stay, closed ones are left out.

### One main window

`$mod+m` gives a workspace one large window with the others in columns beside it, which suits large screens:

```
┌──────┬──────────────┬──────┐
│  3   │              │  2   │
├──────┤      1       ├──────┤
│  5   │              │  4   │
└──────┴──────────────┴──────┘
```

New windows go to the column with fewer windows. `$mod+Shift+m` makes the active window the main one; the two swap places. When the
main window is closed, the next one takes its place, and moving and resizing work as usual. `$mod+m` again switches back.

```
main_layout center 50             # center | left | right, and the width in percent
main_new_windows column           # column | main (a new window becomes the main one)
workspace_layout main             # every new workspace starts like this
```

## Dock

![The dock](docs/images/dock.png)

A glass dock takes the place of the Windows taskbar, in separate groups:

- **Performance graphs** – the same as on the bar. Click one for Task Manager.
- **Start and programs** – the Start button and your programs. Icons grow under the mouse. It starts with the programs
  pinned to your Windows taskbar and follows them until you change something in the dock (right-click an icon: pin,
  unpin, move). A light marks running programs, a wider one the active program.
  Click: start, focus, minimize, or go through its windows. Middle-click: a new window.
- **Notification area** – the icons of programs that live there, with their own clicks and menus, network, sound
  (scroll to change the volume), battery and the clock.

The **Windows taskbar is hidden completely** while Mozaic runs, and its space goes to your windows. It returns when
Mozaic exits, also after an error. If Mozaic is killed from outside, start it again (or restart Explorer) to get it back;
`taskbar show` shows it at any time. `dock off` in the config keeps the Windows taskbar and shows no dock.

## Side column

![The side column in three looks](docs/images/side-column.png)

A column on the left or right side of the screen, off by default. Switch it on in the settings app (**Side column**), or
show and hide it with `$mod+c`. Windows never cover it; a fullscreen window hides it. From top to bottom:

- **Performance graphs** – the same as on the bar and the dock, one below the other. Click one for Task Manager. If you
  want them only here, use `graphs none` in `bar` and leave out `graphs` in the `groups` of `dock`.
- **Calendar** – click a day to select it; the arrows or the mouse wheel change the month, a click on its name goes back
  to today. Dots show the days with events, in the colors of your calendars.
- **Events of the selected day** – what is happening now stands out, what is over is dimmed. Click an event, or
  double-click a day, to open that day in Google Calendar.

### Connecting Google Calendar

**With your Google account** you see everything: your own calendars, those others share with you, the ones you subscribe to,
holidays, birthdays and tasks, in the colors they have in Google. Calendars you add later appear by themselves, and each can
be switched off.

Google only lets registered programs in. Mozaic has no registration of its own; you make one for yourself, once, in
Google's [personal mode](https://support.google.com/cloud/answer/15544987): it is free, needs no review by Google and only
works with your account. Settings app → **Side column** → *Connect a Google account* leads through it:

1. *Open the Google page*, choose *Desktop app*, accept the terms, *Continue*, then *Download JSON* (it is only offered once).
2. *Open the Google page* for the project you just made, and switch on the Google Calendar API and the Google Tasks API.
3. *Choose file…*, then *Sign in with Google*, with the same account.

- You sign in on Google's page in your own browser. Mozaic never sees the password and may only read calendars and tasks.
- The key Google gives Mozaic is stored in `%LOCALAPPDATA%\Mozaic`, encrypted for your Windows account, together with the
  events of the last download. *Disconnect* deletes both and gives the key back to Google; you can also take it back in
  [your Google account](https://myaccount.google.com/connections).
- Events you declined and your working location are left out. Tasks appear on the day they are due; Google does not tell
  other programs the time.
- If Google asks you to sign in again (after you changed your password, for example), the side column says so; a click on
  that message opens the settings.

**With an address**, for a single calendar without signing in, and for calendars from other services:

1. Settings app → **Side column** → *Add calendars*. Leave this window open.
2. In the browser, open the [settings of Google Calendar](https://calendar.google.com/calendar/r/settings), click a
   calendar under *Settings for my calendars*, then *Integrate calendar*, and copy the *Secret address in iCal format*.
3. The calendar appears in the window by itself, with its name and a color. When you have all of them, click *Add*.

While the window is open, it picks up addresses of Google calendars from the clipboard and nothing else; *Paste addresses*
takes several at once, and any other calendar in the iCal format (an `https` or `webcal` address, or an `.ics` file on your
computer).

- Google gives the secret address for the calendars under *Settings for my calendars*. A calendar of somebody else may only
  have a *public* address, which works if its owner made it public (holidays, for example).
- Whoever has the secret address can read the calendar. That is why it is **not** in the config file: Mozaic keeps it and
  the downloaded events in `%LOCALAPPDATA%\Mozaic`, encrypted for your Windows account, and never writes it to the log.
  If it got into the wrong hands, *Reset* next to it in Google Calendar creates a new one.
- Google can take longer to pass on a change to this address.
- With a work or school account, the administrator can switch off the secret address.

The events are downloaded every 15 minutes (`refresh`). Without a connection you see those from the last download.

```
sidebar {                                  # or: sidebar on
    enabled yes
    position right                         # left | right
    width 320
    show graphs calendar events            # what to show, top to bottom
    graphs cpu cpufreq cputemp gpu ram net audio
    graph_height 54
    week_start auto                        # auto (like Windows) | monday | sunday | saturday
    week_numbers no
    refresh 15                             # minutes between downloads
    output primary                         # or DISPLAY2, or * for every monitor
}
```

## Game mode

While a game is in front in fullscreen, Mozaic stays out of its way: its shortcuts and mouse control, animations, graphs
and the lights of a Corsair keyboard are switched off. When you leave the game or go back to the desktop, everything
returns by itself.

Games are recognized by where they are installed (Steam, Epic, GOG, EA, Ubisoft, Xbox and others), by the list of games
Windows keeps, and by exclusive Direct3D fullscreen. `$mod+g` switches the mode by hand; this shortcut keeps working in a
game. When it switches the mode off, it stays off for that game. What Mozaic gets wrong can be corrected, on the
**General** page or in the config:

```
game_mode {                                # or: game_mode off
    auto yes                               # no = only by hand
    pause shortcuts animations graphs lights
    game "SomeGame.exe"
    not_game "SomePlayer.exe"
}
```

## Neumorphic skin

![The neumorphic skin](docs/images/neumorphism.png)

`skin neumorphism` (settings app: **Appearance** → *Skin*) makes everything Mozaic draws look like it is pressed out of
one soft material. The active window is raised, with a thin line in the accent color; the others are recessed. When the
focus moves, they rise and sink. The icons of the dock lie in a trough, graphs, tabs and workspaces in recesses, and
what is active rises out of them. Launcher, cheat sheet, messages and the settings app follow.

Colors, shadows and texts are all derived from the color of the material, so any color works, light or dark:

```
skin neumorphism                  # classic | neumorphism

neumorphism {
    theme auto                    # auto (like Windows) | light | dark
    background auto               # own color of the material, e.g. #d9cfe8
    accent auto                   # color of what is active; auto = indicator color of client.focused
    depth 6                       # how far things rise and sink, in pixels (1-16)
    intensity 60                  # strength of light and shadow in percent (10-100)
    radius 16                     # rounded corners of the frames around windows
    bezel 7                       # width of these frames
    inactive recessed             # windows without the focus: recessed | flat
    accent_line yes               # line around the active window
    desk yes                      # the material covers the desktop; no = the wallpaper stays visible
    animation yes
}
bindsym $mod+Shift+t skin toggle  # also: skin classic | neumorphism | light | dark
```

![The dark variant](docs/images/neumorphism-dark.png)

Your wallpaper is not changed, only covered, and menus keep the look of Windows. `border_radius`, `default_border` and
`window_border_colors` have no effect in this skin; gaps should be at least 10 or so, as the shadows need some room.

## Shortcuts on the keys of a Corsair keyboard

With a Corsair RGB keyboard and iCUE, the keys themselves show the shortcuts, in the colors of the cheat sheet: while
`$mod` is held (add Shift for the other layer), while the cheat sheet is on the screen, or both. Keys without a shortcut
go dark; when you let go, your own lighting from iCUE is back.

1. Download `iCUESDK_<version>.zip` from [Corsair's releases](https://github.com/CorsairOfficial/cue-sdk/releases/latest).
   Corsair's license does not allow Mozaic to include the library.
2. In the settings app, page **General** → *Lights of a Corsair keyboard* → *Add library…*, choose the zip. (Or put
   `iCUESDK.x64_2019.dll` from it next to your config file or `Mozaic.exe`, and reload.)
3. iCUE (4.31 or newer) must run and allow other programs to control the lights (its SDK setting). The settings page
   shows whether Mozaic is connected.

This has to be done once: the library stays next to your config when you update Mozaic. Choose when the keys light up
on the same settings page or in the config:

| `keyboard_lights` | The keys show the shortcuts |
|---|---|
| `mod cheatsheet` (or `both`, `on`) | while `$mod` is held and while the cheat sheet is on the screen — the default |
| `mod` | only while `$mod` is held |
| `cheatsheet` | only while the cheat sheet is on the screen |
| `off` | never; Mozaic doesn't connect to iCUE |

- The colors mean the same as [above](#keyboard-shortcuts): blue focus, green workspaces, purple layout and size, red
  window, pink programs, yellow modes. The modifiers you hold are light blue.
- Only keys change; the logo and light bars keep their colors. With Alt as `$mod`, only the left Alt counts, as the
  right one is AltGr.
- Mozaic connects by itself when iCUE starts later, restarts or updates. Nothing in your iCUE profiles is changed: the
  colors are a layer on top, which goes away when Mozaic ends.
- **Nothing lights up?** `mozaic-msg -t get_keyboard_lights` (or the settings page) tells why:

| `state` | What to do |
|---|---|
| `connected` | It works; `keyboards` lists what iCUE found |
| `no_library` | Add the library (steps 1–2) |
| `no_icue` | Start iCUE. It and Mozaic must run with the same rights: both as administrator, or neither |
| `refused` | Allow other programs to control the lights in the settings of iCUE |
| `no_keyboard` | iCUE runs but shows no keyboard: check it in iCUE itself |
| `library`, `error` | The library can't be used: download it again; details are in the log |
| `off` | Switch it on (`keyboard_lights`) |

Tested with a K70 RGB MK.2 Low Profile and iCUE 5.

## Settings app

Everything can be changed without touching the config file — and the file keeps your comments and ordering,
because the editor changes only the lines it has to.

![Mozaic Settings – appearance with live preview](docs/images/settings-appearance.png)

| Page | What you can do |
|---|---|
| **Guide** | Keyboard cheat sheet per modifier layer and binding mode (hover a key for the exact command), the basics, *show at startup* |
| **General** | `$mod` (Alt/Win), terminal, lights of a Corsair keyboard, autotiling, layout with a main window, game mode, focus behaviour, mouse dragging, layout memory, on-screen display |
| **Appearance** | Skin (classic, or neumorphism with its material, depth, light, rounding and more), gaps, smart gaps, colored Windows 11 borders, focus frame and its rounding, corner style, title bars (icon, rounding, buttons), group lines and their color, fading of unused windows, font, window colors — with a live preview |
| **Bar** | Position, height, workspace buttons with app icons and tile outlines, performance graphs (which ones, width, update rate, colors), title, status blocks and date format, status program, colors, auto-hide the Windows taskbar |
| **Dock** | Groups and their arrangement, pinned programs, icon size and magnification, glass tint and colors, graphs, monitor, hiding the Windows taskbar |
| **Side column** | Side and width, what it shows, your calendars, first day of the week, graphs |
| **Keyboard shortcuts** | Search, add, edit (press the keys to record them), delete; conflicts are marked |
| **Window rules** | Pick a running window and choose: float, float on every workspace, open on workspace N, don't focus, don't manage, or any commands |
| **Workspaces** | Names (e.g. `2:web`) and the monitor each workspace lives on |
| **Startup** | Start with Windows, programs to run with Mozaic |
| **Config file** | The raw file with i3 syntax highlighting and live error checking |
| **Diagnostics** | Every open window and why it is (not) managed, run any command, reload/restart, log |

*Save and apply* writes the file (keeping a `.bak`) and reloads Mozaic. While you record a shortcut, Mozaic's
hotkeys are paused so it does not swallow the keys.

## How it works (i3 semantics)

Everything follows i3's tree: monitors → workspaces → split/tabbed/stacked containers → windows, each
container with its own focus history. New windows open after the focused one; `split v` then opening a window
nests it; `move` enters and leaves containers exactly like i3's `tree_move`; focusing into a container returns to
its last focused window; empty workspaces disappear when you leave them; gaps follow i3-gaps (outer is added to
inner at the edges). Windows on hidden workspaces and in inactive tabs are hidden, like on Windows' virtual
desktops.

### Better than i3 on Windows

| | |
|---|---|
| **Layout survives restarts and crashes** | The tree is saved continuously; `restart`, a crash or relaunch restores it for windows that still exist. |
| **Never loses a window** | Hidden windows are recorded on disk; if Mozaic is killed, the next start shows them again. Exiting always shows everything, and never leaves Mozaic running: if a window or the shell stops responding while Mozaic exits, it shows the hidden windows and ends after 8 s anyway (the log says what got stuck). |
| **Puts your desktop back** | The size and position of every window is remembered before Mozaic touches it, and restored when Mozaic exits (`restore_positions`). If Mozaic is killed, the next run still knows the original places. |
| **Undo** | `$mod+u` takes back the last change of the layout, up to 50 steps, `$mod+Shift+u` brings it back. |
| **One main window** | A large window in the middle and the others in columns at both sides ([more](#one-main-window)). |
| **Side column** | Graphs, a month calendar and the events of the selected day from Google Calendar ([more](#side-column)). |
| **Game mode** | Notices fullscreen games and switches off what could disturb them ([more](#game-mode)). |
| **Autotiling** | Optional spiral layout: new windows split the focused one along its longer side (the popular i3 add-on, built in). |
| **No useless nesting** | Split containers left with one child are flattened automatically. |
| **Windows 11 integration** | Focus shown with the native colored window border, optional square corners, invisible resize borders compensated so gaps are pixel-exact. |
| **Title bars that control the tile** | Optional rounded title bars above every window (and the same look for tabs), with the app icon and buttons: where the next window opens, layout (split / stacked / tabbed), floating, fullscreen, close. |
| **Rounded focus frame** | `default_border pixel N` with `border_radius` — smooth, anti-aliased corners. |
| **Groups on the bar** | Workspace buttons outline the icons of windows that share a tile. |
| **Performance graphs on the bar** | CPU usage, CPU frequency, CPU temperature, GPU (usage and temperature), RAM, network download/upload and a stereo sound waveform — smooth anti-aliased charts, each its own small window that repaints alone. Cheap: performance counters only for what is switched on, NVML for NVIDIA GPUs, adapter byte counters for the network, the volume-mixer meter for sound (no audio is recorded). Click one for Task Manager. |
| **Mouse tiling** | Drag-and-drop re-tiling with preview, edge-drag resizing, `$mod`+drag. Snap Assist is dismissed after a tiled drag. |
| **Launcher & command palette** | Fuzzy launcher over the whole Start menu (Store apps too) and `PATH`, ranked by usage; window switcher; `$mod+F1` lists every shortcut and command. |
| **Cheat sheet while you hold the keys** | Hold `` $mod+` `` and every shortcut appears on a keyboard over your windows, colored by what it does; Shift switches to the `$mod+Shift` keys. |
| **Shortcuts on the keys themselves** | A Corsair RGB keyboard lights up in the colors of the cheat sheet while you hold `$mod` or look at the cheat sheet ([setup](#shortcuts-on-the-keys-of-a-corsair-keyboard)). |
| **See the groups** | Lines in the gaps join the windows of one tile — a part of the workspace you split into several windows (the focused tile brightest). A current flows along them when the focus or layout changes and while `$mod` is held (the left Alt only: the right one is AltGr for typing letters) — and costs nothing the rest of the time. Color: `group_lines_color`. |
| **Fade what you aren't using** | The active window is opaque, the one used before it 90%, older ones fade further (down to 70%) — with smooth transitions. Exiting makes every window fully visible at once, even one whose application hangs; if Mozaic is killed, the next start does it. |
| **`focus last`** | Jump back to the previously focused window, on any workspace. |
| **Bar with app icons, OSD** | Workspace buttons show the icons of their apps; switching workspace or mode flashes its name in the middle of the screen. |
| **Diagnostics** | "Why isn't this window tiled?" — every window with Mozaic's reason (elevated, tool window, ignore rule, …). |
| **Apps that fight back** | Windows that move themselves are put back; native fullscreen (F11, video, games) and maximize are respected. |
| **Minimize-aware, urgency** | Minimizing removes a window from the layout and restoring puts it back; flashing windows mark their workspace urgent. |

## Configuration

The config is i3 syntax: `set`, `bindsym`/`bindcode` (`--release`), `mode "name" { … }`, `exec`/`exec_always`,
`for_window`, `assign`, `no_focus`, `workspace N output X`, `gaps`, `smart_gaps`, `default_border`,
`default_orientation`, `workspace_layout`, `focus_follows_mouse`, `mouse_warping`, `focus_wrapping`,
`workspace_auto_back_and_forth`, `focus_on_window_activation`, `floating_modifier`, `client.*` colors, `font`,
`include`, and `bar { … }` with `colors { … }`. X11-only directives are accepted and ignored, so existing i3
configs load; real mistakes are shown in a notification, in the bar and in the settings app.

Windows-specific notes:

- **Criteria**: `class` matches the window class *or* the process name (`[class="firefox"]` works),
  `process`/`exe`/`instance` match the process name (with or without `.exe`, case-insensitive), `title` is a
  case-sensitive regex like in i3. Also `window_type="dialog"`, `floating`, `tiling`, `con_mark`, `id`, `con_id`,
  `urgent`. Values may use `"double"` or `'single'` quotes.
- **Outputs** are named `DISPLAY1`, `DISPLAY2`, … (see `mozaic-msg -t get_outputs`), `primary`, or by position `1`, `2`.
- **Keys**: X keysym names (`Return`, `space`, `minus`, `grave`, `F1`, `XF86AudioMute`, …) map to virtual keys of
  your keyboard layout. `bindcode` takes a Windows virtual-key code.

Extensions (all optional):

```
skin classic                      # classic | neumorphism (see "Neumorphic skin")
autotiling no                     # spiral tiling
main_layout center 50             # where the main window is and its width (see "One main window")
main_new_windows column           # column | main
osd yes                           # show workspace / mode name when it changes
welcome yes                       # open the shortcut guide when Mozaic starts
group_lines on                    # on | always (current flows all the time) | off
group_lines_color #2e9ef4         # default: the client.focused indicator color
keyboard_lights mod cheatsheet    # shortcuts on the keys of a Corsair keyboard: mod | cheatsheet | both | off
inactive_opacity 90 70            # previously used window %, oldest windows %; or off
opacity_ignore [process="^mpv$"]  # windows that always stay opaque
border_radius 10                  # rounded corners of the focus frame (default_border pixel N)
titlebars no                      # title bars drawn by Mozaic above every tiled window
titlebar_icons yes                # app icon at the start of title bars and tabs
titlebar_radius 6                 # rounded corners of title bars and tabs
titlebar_buttons split layout floating fullscreen close   # or none
ignore [process="SomeOverlay"]    # never manage matching windows
window_border_colors yes          # color native borders with client.* child_border colors
corner_style default              # default | square | round | small
floating_always_on_top yes
flatten_containers yes
tiling_drag on
remember_layout yes
restore_positions yes             # windows return to where they were before Mozaic when it exits

bar {
    position top                           # top | bottom
    # height 30                            # pixels at 100%; without this line it fits the font and the graphs
    # output DISPLAY2                      # only on this monitor (default: a bar on every monitor)
    # mode invisible                       # no bar
    status_blocks "cpu memory battery disk datetime"
    status_interval 2                      # seconds between updates of the status blocks
    datetime_format "ddd d MMM  HH:mm"     # .NET format, your locale
    status_command <program>               # or any i3bar-protocol / plain-text status program
    workspace_buttons yes
    workspace_icons yes
    workspace_groups yes                   # outline the icons of windows that share a tile
    graphs none                            # cpu cpufreq cputemp gpu ram net audio; without this line they are on
                                           # the bar only when the dock shows none
    graph_width 150                        # each graph, pixels at 100%; the bar gets taller (34 px) unless height is set
    graph_interval 1000                    # ms between samples (sound is drawn 15 times a second while it plays)
    # colors { graph_background … graph_text … graph_cpu … graph_cpufreq … graph_cputemp … graph_gpu … graph_ram … graph_down … graph_up … graph_audio … }
    show_title yes
}

dock {                                     # or: dock off
    groups graphs start apps tray          # what to show, left to right
    align spread                           # spread: programs in the middle, the rest at the edges | center
    icon_size 48
    magnify 170                            # icon under the mouse in percent, or no
    opacity 55                             # tint of the glass in percent
    margin 8                               # distance from the edge of the screen
    hide_taskbar yes
    show_running yes                       # also running programs that are not pinned
    clock yes
    output *                               # a dock on every monitor (default: the primary one)
    pin "C:\Program Files\Notepad++\notepad++.exe" "Notepad++"   # none = the programs pinned to the taskbar
    tray_ignore "Some program.exe"
    graphs cpu cpufreq cputemp gpu ram net audio
    graph_width 120
    # colors { background … text … indicator … urgent … }   # graph colors: those of the bar
}

# sidebar { … } and game_mode { … }: see "Side column" and "Game mode"
```

### Commands

For `bindsym`, `for_window`, `mozaic-msg` and the command field on the **Diagnostics** page. i3's own commands work as in i3
(`focus`, `move`, `split`, `layout`, `resize`, `floating`, `fullscreen`, `sticky`, `scratchpad`, `workspace`, `mark`, `swap`,
`gaps`, `border`, `mode`, `exec`, `kill`, `reload`, `restart`, `exit`, …). Mozaic adds:

| Command | What it does |
|---|---|
| `undo`, `redo` | Take back the last change of the layout, and do it again |
| `layout main [toggle]`, `swap main` | One large window with columns beside it; make the active window the large one |
| `focus last` | Go to the previously active window, on any workspace |
| `balance` | Give all windows of the workspace the same size |
| `launcher [apps\|windows\|commands]` | Start a program, go to a window, or search the shortcuts and commands |
| `cheatsheet [show\|hide\|toggle]` | The keyboard with all shortcuts; bound to a key, it stays while the key is held |
| `dock show\|hide\|toggle` | The dock |
| `taskbar show\|hide\|toggle` | The Windows taskbar |
| `sidebar show\|hide\|toggle\|refresh` | The side column; `refresh` downloads the calendars now |
| `sidebar month next\|previous\|today` | Another month in the calendar |
| `sidebar day next\|previous\|today\|<yyyy-mm-dd>` | Select a day |
| `game_mode on\|off\|toggle\|auto` | The game mode by hand; `auto` = notice games again |
| `skin classic\|neumorphism\|toggle\|light\|dark` | Change the look while Mozaic runs |
| `settings` | Open the settings app |
| `confirm "question?" <command>` | Ask first |
| `pause [on\|off]`, `hotkeys on\|off` | Stop arranging windows; stop reacting to shortcuts |
| `retile` | Put every window back in its place |

## mozaic-msg

The `i3-msg` equivalent (same message types, JSON replies, named pipe per user session):

```powershell
mozaic-msg workspace 3
mozaic-msg "[process=firefox] move container to workspace 2; workspace 2"
mozaic-msg -t get_tree
mozaic-msg -t get_candidates      # every window and why it is / isn't managed
mozaic-msg -t get_dock            # what the dock shows: programs, tray icons, panels
mozaic-msg -t get_keyboard_lights # connection to iCUE, keyboards, number of lit keys
mozaic-msg -t get_skin            # the skin, its colors, which windows are raised or recessed
mozaic-msg -t get_sidebar         # the side column: selected day, events, panels (never the addresses of calendars)
mozaic-msg -t get_game_mode       # whether the game mode is on, why, and what is switched off
mozaic-msg -t subscribe '["window","mode"]'
```

## Why Alt and not the Win key?

Windows reserves many Win combinations (Win+L locks the session and can never be intercepted, Win+Space switches
the input language). Alt avoids those; Mozaic swallows only the combinations you bind and injects a dummy key so
releasing Alt/Win never opens a menu bar or the Start menu. To use Win, pick it on the *General* page (or
`set $mod Win`).

## Tips & limitations

- **The Windows taskbar did not come back?** That happens only when Mozaic was killed from outside. Start it again and
  exit normally, or restart Windows Explorer in Task Manager.
- **A shortcut does nothing?** Look at whether tiling is paused or the game mode is on (menu of the tray icon), and
  whether a window that runs as administrator is active (see below). `$mod+F1` lists the shortcuts that are in effect.
- **CPU temperature**: Windows has no API for it without a driver. The graph reads it from HWiNFO (Settings →
  *Shared Memory Support*) or LibreHardwareMonitor (*Options → Remote Web Server → Run*, port 8085) when one runs;
  many laptops also expose it as an ACPI thermal zone. Otherwise the panel says *no sensor*.
- **Elevated windows** (e.g. Task Manager) can't be controlled by a non-elevated process, and Windows doesn't
  deliver hotkeys to Mozaic while one has focus. Run Mozaic as administrator if you want them tiled.
- Windows' *Snap layouts* flyout (dragging to the top of the screen) can be turned off in Settings → System →
  Multitasking.
- Use either Mozaic workspaces or Windows virtual desktops.
- The settings app renders in software by default (some GPU drivers show an empty WPF window); set
  `MOZAIC_RENDER=hardware` to use the GPU. `MOZAIC_LANG=en|pl` overrides the UI language.
- **Internet**: Mozaic goes online only for the calendars you added. It doesn't look for updates and never sends usage data.
- **Files**: config `%USERPROFILE%\.config\mozaic\config`; log, saved layout, launcher history and (encrypted) calendars in
  `%LOCALAPPDATA%\Mozaic`. `Mozaic.exe --dry-run --dump tree.json` shows what would be managed without touching
  anything; `--debug` enables verbose logging.

## Development

```
src/Mozaic.Core      pure logic: i3 tree, layout engine, undo, config + command parsers, lossless config editing, iCal
src/Mozaic           Win32 layer: hooks, window control, sync engine, bar, dock, side column, notification area host, tabs, OSD,
                     cheat sheet, group lines, opacity, tray, launcher, IPC
src/MozaicSettings   WPF settings app and keyboard guide
src/MozaicMsg        mozaic-msg CLI
src/Shared           code linked into both apps (IPC protocol, translations, keyboard labels and lights, taskbar pins, calendars, Google account)
tests/               xUnit tests + live end-to-end tests
```

```powershell
dotnet test tests/Mozaic.Tests                 # 210 unit tests (tree, layout, undo, calendar, skin, parsers, config editing)
powershell -File tests\live-test.ps1          # 68 checks against real windows (isolated instance)
powershell -File tests\dock-test.ps1          # 40 checks of the dock: hiding the taskbar, tray icons, crash, exit
powershell -File tests\icue-test.ps1          # 28 checks of the keyboard lights, with a stand-in for iCUE
powershell -File tests\skin-test.ps1          # 30 checks of the neumorphic skin: raised, recessed, order, switching, cost
powershell -File tests\layout-test.ps1        # 37 checks of undo, the main window and the game mode
powershell -File tests\sidebar-test.ps1       # 46 checks of the side column, with a calendar and a web server that plays Google
powershell -File tests\input-test.ps1         # hotkeys, cheat sheet, title-bar drag, $mod+drag, edge resize
```

The live tests run a separate instance (`--instance test --manage-only ^MZTEST --no-hotkeys`) that only manages
its own test windows and aborts if anything else would be managed. The test windows use Mozaic's own window
class, so a Mozaic that manages your desktop at the same time ignores them. `input-test.ps1` moves the mouse and
sends keys for a few seconds; with `-KeysOnly` it skips the mouse part (use that while your own Mozaic is
running, since a drag could land on one of its windows). `dock-test.ps1` runs on a separate, invisible desktop with a
stand-in for the taskbar (`ShellMock.cs`), so your own taskbar is never touched. `skin-test.ps1` (with
`-Pictures <folder>` it saves what Mozaic draws) and `icue-test.ps1` run there too; the latter compiles a stand-in for
the iCUE library (`IcueMock.cpp`), so it needs neither a Corsair keyboard nor iCUE. `layout-test.ps1` and
`sidebar-test.ps1` use that desktop as well. All tests on it can run at the same time.

`Mozaic.exe --render-dock dock.png [--mouse 0.4] [--wallpaper file] [--config file]` draws the dock to a PNG without showing
it, `--render-sidebar column.png` the side column with sample events.

`MozaicSettings.exe --page appearance --render-to page.png [--render-height 2300]` renders a settings page to a
PNG without opening a window (for documentation and checks).

GitHub Actions builds and unit-tests every push. To publish a release:

1. Set the version in `Directory.Build.props` and describe the changes in a section `## <version> (<date>)` of
   `CHANGELOG.md`; commit and push.
2. Push a tag with the same version. The workflow builds `Mozaic-<version>-win-x64.zip` and creates the release. Its notes
   are that section followed by `.github/release-notes.md`. A version with a suffix (`v0.3.0-beta.1`) becomes a pre-release.

```powershell
git tag -a v0.2.0 -m "Mozaic 0.2.0"
git push origin v0.2.0
```

## Credits

Mozaic is inspired by [i3](https://i3wm.org) by Michael Stapelberg and contributors. Its tree, commands and config syntax
follow i3's, and parts of the tree code are translated from it. Mozaic is a separate project, not made or endorsed by the i3
developers. The config editor in the settings is [AvalonEdit](https://github.com/icsharpcode/AvalonEdit). The licenses are in
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

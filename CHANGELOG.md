# Changelog

The section of a version also becomes the *What's new* part of its release notes.

## 0.2.1 (2026-12-31)

- The licenses of the software Mozaic is partly based on or contains (i3, AvalonEdit, the .NET runtime) are now part of the download and of the repository, in `THIRD-PARTY-NOTICES.txt`. They were missing before.
- Nothing changes in how Mozaic works.

## 0.2.0 (2026-12-29)

**New**

- **Dock** instead of the Windows taskbar: Start button, your pinned and running programs with icons that grow under the mouse, performance graphs and the notification area, in separate glass groups. The Windows taskbar is hidden completely while Mozaic runs and comes back when it exits.
- **Performance graphs**: CPU usage, frequency and temperature, GPU, RAM, network and sound, on the dock, the bar or the side column.
- **Side column** on the left or right (`$mod+c`): graphs, a month calendar and the events of the selected day. Connect your Google account to see all its calendars and tasks (read-only), or add single calendars by their iCal address.
- **Neumorphic skin**, light or dark, in any color: everything Mozaic draws is pressed out of one soft material, the active window is raised, the others are recessed.
- **Undo** and redo for the layout (`$mod+u`, `$mod+Shift+u`), up to 50 steps.
- **One main window** (`$mod+m`): a large window with the others in columns beside it.
- **Game mode** (`$mod+g`): notices fullscreen games and switches off shortcuts, animations, graphs and lights meanwhile.
- **Cheat sheet**: hold `` $mod+` `` to see every shortcut on a keyboard over your windows; add Shift for the other layer.
- **Corsair keyboards**: the keys light up in the colors of the cheat sheet (needs iCUE and Corsair's SDK library).
- **Title bars** drawn by Mozaic, with the program's icon and buttons that control the tile; rounded corners for them and for the focus frame.
- **Lines between the windows of one tile**, with a current that flows along them, and outlines around their icons on the bar.
- **Fading** of windows you have not used for a while.
- **Windows return to their size and position** from before Mozaic when it exits.
- `$mod+Shift+x` exits Mozaic at once, without the question.

**Fixed**

- Mozaic could stay in the process list after exiting and block the next start.
- Exiting while a menu was open took several seconds.
- Reloading the config while `$mod` was held could lose the release of the key.

**When you update from 0.1.0**

- Your config keeps working. What it does not mention gets the default, so the dock replaces the Windows taskbar and windows you don't use fade. `dock off` and `inactive_opacity off` switch that off (settings app: *Dock*, *Appearance*).
- `` $mod+` `` still jumps to the previous window if your config says so, as the one written by 0.1.0 does. The cheat sheet is then on `` $mod+Shift+` `` only. To get the new keys, change that line to `` bindsym $mod+grave cheatsheet `` and add `bindsym $mod+o focus last`.

## 0.1.0 (2026-11-08)

First release: i3's tree, commands and config syntax on Windows 11, with a bar, launcher and window switcher, tiling with the mouse, a layout that survives restarts, the settings app with the keyboard guide (English and Polish), and `mozaic-msg`.

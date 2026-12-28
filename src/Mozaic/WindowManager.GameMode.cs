using System.Text.Json;
using Microsoft.Win32;
using Mozaic.Core;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic;

/// <summary>
/// The game mode: while a game is in front in fullscreen, Mozaic switches off what could get in its way (shortcuts,
/// the mouse hook, animations, graphs and the lights of the keyboard) and brings it all back afterwards.
/// </summary>
internal sealed partial class WindowManager
{
    private bool? _gameManual; // from the command "game_mode"; false lasts as long as the game stays in front
    private IntPtr _gameWindow, _gameIgnored;
    private string _gameReason = "";
    private nuint _gameTimer;
    private int _gameChecks;

    public bool GameMode { get; private set; }

    /// <summary>Whether something ("graphs", "lights", ...) is switched off right now because of a game.</summary>
    public bool PausedForGame(string what) => GameMode && Config.GameMode.Pause.Contains(what);

    /// <summary>game_mode on|off|toggle|auto</summary>
    public string? GameModeCommand(string arg)
    {
        bool on;
        switch (arg)
        {
            case "on" or "enable" or "yes": on = true; break;
            case "off" or "disable" or "no": on = false; break;
            case "toggle" or "": on = !GameMode; break;
            case "auto":
                _gameManual = null;
                _gameIgnored = 0;
                CheckGame();
                return null;
            default: return "usage: game_mode on|off|toggle|auto";
        }
        _gameManual = on ? true : null;
        // Switched off during a game: not on again before another window was in front.
        _gameIgnored = on ? 0 : WindowInFront();
        SetGameMode(on, 0, "command");
        ShowOsd(L.T(on ? "game mode on" : "game mode off"));
        return null;
    }

    /// <summary>On the invisible desktop of the tests Windows knows no foreground window: there it is the focused one.</summary>
    private IntPtr WindowInFront()
    {
        var fg = User32.GetForegroundWindow();
        return fg == 0 && Options.TestShell ? Tree.FocusedWindow?.Handle ?? 0 : fg;
    }

    /// <summary>Another window is in front, or the one in front changed its size.</summary>
    private void OnGameWinEvent(uint ev, IntPtr hwnd)
    {
        if (ev == C.EVENT_SYSTEM_FOREGROUND)
        {
            if (hwnd != _gameIgnored) _gameIgnored = 0;
            // Back to the desktop: the shortcuts work again at once.
            if (GameMode && _gameManual == null && hwnd != _gameWindow && !Win32Window.IsOwnWindow(hwnd)) ScheduleGameCheck(30);
            else ScheduleGameCheck(200);
            _gameChecks = 0;
        }
        else if (ev == C.EVENT_OBJECT_LOCATIONCHANGE && _gameTimer == 0 && hwnd == WindowInFront())
        {
            _gameChecks = 0;
            ScheduleGameCheck(200);
        }
        else if (ev is C.EVENT_OBJECT_DESTROY or C.EVENT_OBJECT_HIDE && hwnd == _gameWindow && hwnd != 0) ScheduleGameCheck(30);
    }

    private void ScheduleGameCheck(int ms)
    {
        if (!Config.GameMode.Auto && !GameMode) return;
        Dispatcher.ClearTimer(ref _gameTimer);
        _gameTimer = Dispatcher.SetTimeout(ms, () =>
        {
            _gameTimer = 0;
            CheckGame();
        });
    }

    private void CheckGame()
    {
        if (_stopping || _gameManual == true) return;
        var fg = WindowInFront();
        bool covers = false;
        string? reason = null;
        if (Config.GameMode.Auto && !Paused && fg != 0 && fg != _gameIgnored) reason = FindGame(fg, out covers);
        SetGameMode(reason != null, reason != null ? fg : 0, reason ?? "");
        // Games switch to fullscreen, and Windows recognizes them, some time after their window appeared.
        if (reason == null && covers && _gameChecks++ < 5) ScheduleGameCheck(2000);
    }

    /// <summary>Why the window is a game in fullscreen, or null.</summary>
    private string? FindGame(IntPtr hwnd, out bool covers)
    {
        covers = false;
        uint pid = WindowQuery.Pid(hwnd);
        if (pid == 0 || pid == WindowQuery.OwnPid || (Options.ManageOnly != null && !_windows.ContainsKey(hwnd))) return null;
        if (User32.IsIconic(hwnd) || !User32.IsWindowVisible(hwnd) || Monitors.BoundsForWindow(hwnd) is not Rect m) return null;
        var r = WindowQuery.FrameRect(hwnd);
        if (r.Left > m.Left || r.Top > m.Top || r.Right < m.Right || r.Bottom < m.Bottom) return null;
        var cls = WindowQuery.ClassName(hwnd);
        if (Options.ManageOnly == null && WindowRules.IsSystemClass(cls)) return null; // the windows of the tests have the class of Mozaic
        covers = true;
        var path = WindowQuery.ProcessPath(WindowQuery.EffectivePid(hwnd, cls));
        if (GameRules.FromConfig(Config.GameMode, path) is bool known) return known ? "config" : null;
        if (Options.ManageOnly != null) return null; // tests must not depend on the games of this computer
        if (GameRules.InGameFolder(path)) return "folder";
        if (path.Length > 0 && WindowsKnowsGame(path)) return "windows";
        const int runningD3DFullScreen = 3; // QUNS_RUNNING_D3D_FULL_SCREEN
        return Shell32.SHQueryUserNotificationState(out int state) == 0 && state == runningD3DFullScreen ? "direct3d" : null;
    }

    /// <summary>The games the Xbox Game Bar of Windows recognized on this computer.</summary>
    private static bool WindowsKnowsGame(string exePath)
    {
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
            if (root == null) return false;
            foreach (var name in root.GetSubKeyNames())
            {
                using var key = root.OpenSubKey(name);
                if (key?.GetValue("MatchedExeFullPath") is string exe && exe.Equals(exePath, StringComparison.OrdinalIgnoreCase) &&
                    key.GetValue("Type") is null or 1) return true;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Debug("games known to Windows: " + e.Message);
        }
        return false;
    }

    private void SetGameMode(bool on, IntPtr window, string reason)
    {
        _gameWindow = window;
        _gameReason = reason;
        if (on == GameMode) return;
        GameMode = on;
        Log.Info(on ? $"game mode on ({reason}{(window != 0 ? ": " + WindowQuery.Describe(window) : "")})" : "game mode off");
        ApplyGameMode();
        _ipc?.Broadcast("game_mode", on ? "on" : "off");
    }

    /// <summary>Switches off or on what the config wants; also after the config was loaded again.</summary>
    private void ApplyGameMode()
    {
        if (PausedForGame("shortcuts")) CancelDrag();
        ApplyConfigToHooks();
        InputHooks.SetGameMode(PausedForGame("shortcuts"));
        _lines.SetSuspended(PausedForGame("animations") || _locked);
        _perf.SetPaused(PausedForGame("graphs"));
        _lights.Update();
        _tray?.UpdateTip();
        InvalidateBars();
    }

    /// <summary>get_game_mode: for the settings app and the tests.</summary>
    private void WriteGameMode(Utf8JsonWriter w)
    {
        w.WriteStartObject();
        w.WriteBoolean("active", GameMode);
        w.WriteBoolean("auto", Config.GameMode.Auto);
        w.WriteString("reason", _gameReason);
        w.WriteNumber("window", (long)_gameWindow);
        w.WriteBoolean("shortcuts", !InputHooks.GameMode);
        w.WriteBoolean("mouse_hook", InputHooks.MouseHooked);
        w.WriteBoolean("graphs", !_perf.Paused);
        w.WriteBoolean("animations", !_lines.Suspended);
        w.WriteEndObject();
    }
}

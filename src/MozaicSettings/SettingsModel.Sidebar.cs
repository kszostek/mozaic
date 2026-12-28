using System.IO;
using System.Runtime.CompilerServices;
using Mozaic.Core.Config;

namespace Mozaic.Settings;

/// <summary>The side column, the game mode and the layout with a main window.</summary>
public sealed partial class SettingsModel
{
    private void SetSideShared(string key, string? value)
    {
        Doc.Set(key, value, "sidebar");
        Touch(null);
        OnAllPropertiesChanged();
    }

    /// <summary>A line like "sidebar yes" would win over the block that is written here.</summary>
    private void RemoveShortForm(string name)
    {
        foreach (var li in Doc.Scan().Where(l => l.Block.Length == 0 && l.Tokens.Count == 2 && l.Tokens[0] == name && l.Tokens[1] != "{").Reverse())
            Doc.RemoveLine(li.Index);
    }

    // ---- Side column
    public bool SideEnabled
    {
        get => Parsed.Sidebar.Enabled;
        set
        {
            RemoveShortForm("sidebar");
            SetSideShared("enabled", value ? "yes" : "no");
        }
    }

    public static List<Option> SidePositionOptions { get; } = new()
    {
        new("left", L.T("On the left")),
        new("right", L.T("On the right")),
    };

    public string SidePosition { get => Parsed.Sidebar.Position; set => SetRaw("position", value, "sidebar"); }
    public int SideWidth { get => Parsed.Sidebar.Width; set => SetRaw("width", Inv(Math.Clamp(value, 200, 800)), "sidebar"); }

    public string SideOutput
    {
        get => Parsed.Sidebar.Outputs.Count == 0 ? "primary" : string.Join(", ", Parsed.Sidebar.Outputs);
        set
        {
            if (value == null || value == SideOutput) return; // null while the list of monitors is replaced
            Doc.SetAll("output", value == "primary" ? Array.Empty<string>() : value.Split(", "), "sidebar");
            Touch(nameof(SideOutput));
        }
    }

    public List<Option> SideOutputOptions
    {
        get
        {
            var list = new List<Option> { new("primary", L.T("Primary monitor")), new("*", L.T("All monitors")) };
            foreach (var o in OutputOptions.Where(o => o != "primary")) list.Add(new Option(o, o));
            if (!list.Any(o => o.Value == SideOutput)) list.Add(new Option(SideOutput, SideOutput));
            return list;
        }
    }

    private void SetSidePart(string name, bool on)
    {
        // The order of the config file stays; a part that comes back goes to its usual place.
        var list = Parsed.Sidebar.Show.Where(p => p != name).ToList();
        if (on)
        {
            var after = SidebarConfig.AllParts.SkipWhile(p => p != name).Skip(1).ToHashSet();
            int at = list.FindIndex(after.Contains);
            list.Insert(at < 0 ? list.Count : at, name);
        }
        SetSideShared("show", list.Count == 0 ? "none" : string.Join(' ', list));
    }

    public bool SideGraphs { get => Parsed.Sidebar.Has("graphs"); set => SetSidePart("graphs", value); }
    public bool SideCalendar { get => Parsed.Sidebar.Has("calendar"); set => SetSidePart("calendar", value); }
    public bool SideEvents { get => Parsed.Sidebar.Has("events"); set => SetSidePart("events", value); }

    private void SetSideGraph(string kind, bool on)
    {
        var list = BarConfig.AllGraphs.Where(g => g == kind ? on : Parsed.Sidebar.Graphs.Contains(g)).ToList();
        SetSideShared("graphs", list.Count == 0 ? "none" : string.Join(' ', list));
    }

    public bool SideGraphCpu { get => Parsed.Sidebar.Graphs.Contains("cpu"); set => SetSideGraph("cpu", value); }
    public bool SideGraphCpuFreq { get => Parsed.Sidebar.Graphs.Contains("cpufreq"); set => SetSideGraph("cpufreq", value); }
    public bool SideGraphCpuTemp { get => Parsed.Sidebar.Graphs.Contains("cputemp"); set => SetSideGraph("cputemp", value); }
    public bool SideGraphGpu { get => Parsed.Sidebar.Graphs.Contains("gpu"); set => SetSideGraph("gpu", value); }
    public bool SideGraphRam { get => Parsed.Sidebar.Graphs.Contains("ram"); set => SetSideGraph("ram", value); }
    public bool SideGraphNet { get => Parsed.Sidebar.Graphs.Contains("net"); set => SetSideGraph("net", value); }
    public bool SideGraphAudio { get => Parsed.Sidebar.Graphs.Contains("audio"); set => SetSideGraph("audio", value); }
    public int SideGraphHeight { get => Parsed.Sidebar.GraphHeight; set => SetRaw("graph_height", Inv(Math.Clamp(value, 24, 200)), "sidebar"); }

    public static List<Option> WeekStartOptions { get; } = new()
    {
        new("auto", L.T("As in Windows")),
        new("monday", L.T("Monday")),
        new("sunday", L.T("Sunday")),
        new("saturday", L.T("Saturday")),
    };

    public string SideWeekStart { get => Parsed.Sidebar.WeekStart?.ToString().ToLowerInvariant() ?? "auto"; set => SetRaw("week_start", value, "sidebar"); }
    public bool SideWeekNumbers { get => Parsed.Sidebar.WeekNumbers; set => SetBool("week_numbers", value, "sidebar"); }
    public int SideRefresh { get => Parsed.Sidebar.Refresh; set => SetRaw("refresh", Inv(Math.Clamp(value, 5, 1440)), "sidebar"); }

    // ---- Game mode
    public bool GameAuto
    {
        get => Parsed.GameMode.Auto;
        set
        {
            RemoveShortForm("game_mode");
            SetBool("auto", value, "game_mode");
        }
    }

    private void SetPause(string what, bool on, [CallerMemberName] string? prop = null)
    {
        var list = GameModeConfig.AllPauses.Where(p => p == what ? on : Parsed.GameMode.Pause.Contains(p)).ToList();
        SetRaw("pause", list.Count == 0 ? "none" : string.Join(' ', list), "game_mode", prop);
    }

    public bool GamePauseShortcuts { get => Parsed.GameMode.Pause.Contains("shortcuts"); set => SetPause("shortcuts", value); }
    public bool GamePauseAnimations { get => Parsed.GameMode.Pause.Contains("animations"); set => SetPause("animations", value); }
    public bool GamePauseGraphs { get => Parsed.GameMode.Pause.Contains("graphs"); set => SetPause("graphs", value); }
    public bool GamePauseLights { get => Parsed.GameMode.Pause.Contains("lights"); set => SetPause("lights", value); }

    private void SetPrograms(string key, IEnumerable<string> programs, [CallerMemberName] string? prop = null)
    {
        var list = programs.Select(p => p.Trim().Trim('"')).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Doc.SetAll(key, list.Select(p => "\"" + p + "\"").ToList(), "game_mode");
        Touch(prop);
    }

    /// <summary>One program on each line.</summary>
    public string GamePrograms { get => string.Join(Environment.NewLine, Parsed.GameMode.Games); set => SetPrograms("game", value.Split('\n')); }
    public string NotGamePrograms { get => string.Join(Environment.NewLine, Parsed.GameMode.NotGames); set => SetPrograms("not_game", value.Split('\n')); }

    public void AddGameProgram(bool game, string file)
    {
        file = System.IO.Path.GetFileName(file); // also after the game was moved or updated
        if (game) SetPrograms("game", Parsed.GameMode.Games.Append(file), nameof(GamePrograms));
        else SetPrograms("not_game", Parsed.GameMode.NotGames.Append(file), nameof(NotGamePrograms));
    }

    // ---- Layout with a main window
    public static List<Option> MainPositionOptions { get; } = new()
    {
        new("center", L.T("In the middle, columns on both sides")),
        new("left", L.T("On the left, a column on the right")),
        new("right", L.T("On the right, a column on the left")),
    };

    private void SetMainLayout(string position, int width, [CallerMemberName] string? prop = null) => SetRaw("main_layout", $"{position} {Inv(width)}", "", prop);

    public string MainPosition { get => Parsed.MainPosition; set => SetMainLayout(value, Parsed.MainWidth); }
    public int MainWidth { get => Parsed.MainWidth; set => SetMainLayout(Parsed.MainPosition, Math.Clamp(value, 20, 85)); }

    public static List<Option> MainNewWindowOptions { get; } = new()
    {
        new("column", L.T("Go to a column at the side")),
        new("main", L.T("Become the main window")),
    };

    public string MainNewWindows { get => Parsed.MainTakesNew ? "main" : "column"; set => SetRaw("main_new_windows", value); }
}

using System.Collections.ObjectModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using Mozaic.Core.Config;

namespace Mozaic.Settings;

/// <summary>The "dock" block of the config.</summary>
public sealed partial class SettingsModel
{
    private static string Inv(int v) => v.ToString(CultureInfo.InvariantCulture);

    /// <summary>For changes that other pages show too (graphs move between the bar and the dock).</summary>
    private void SetDockShared(string key, string? value)
    {
        Doc.Set(key, value, "dock");
        Touch(null);
        OnAllPropertiesChanged();
    }

    public bool DockEnabled
    {
        get => Parsed.Dock.Enabled;
        set
        {
            // "dock off" on a line of its own would win over the block.
            foreach (var li in Doc.Scan().Where(l => l.Block.Length == 0 && l.Tokens.Count == 2 && l.Tokens[0] == "dock" && l.Tokens[1] != "{").Reverse())
                Doc.RemoveLine(li.Index);
            SetDockShared("enabled", value ? "yes" : "no");
        }
    }

    // ---- Groups
    private void SetGroup(string name, bool on)
    {
        var list = Parsed.Dock.Groups.Where(g => g != name).ToList();
        if (on)
        {
            // At its usual place: before the first group that normally follows it.
            var after = DockConfig.AllGroups.SkipWhile(g => g != name).Skip(1).ToHashSet();
            int at = list.FindIndex(after.Contains);
            list.Insert(at < 0 ? list.Count : at, name);
        }
        SetDockShared("groups", list.Count == 0 ? "none" : string.Join(' ', list));
    }

    public bool DockGraphs { get => Parsed.Dock.Groups.Contains("graphs"); set => SetGroup("graphs", value); }
    public bool DockStart { get => Parsed.Dock.Groups.Contains("start"); set => SetGroup("start", value); }
    public bool DockApps { get => Parsed.Dock.Groups.Contains("apps"); set => SetGroup("apps", value); }
    public bool DockTray { get => Parsed.Dock.Groups.Contains("tray"); set => SetGroup("tray", value); }

    public static List<Option> DockAlignOptions { get; } = new()
    {
        new("spread", L.T("Programs in the middle, the rest at the edges")),
        new("center", L.T("Everything together in the middle")),
    };

    public string DockAlign { get => Parsed.Dock.Align; set => SetRaw("align", value, "dock"); }

    // ---- Look
    public int DockIconSize { get => Parsed.Dock.IconSize; set => SetRaw("icon_size", Inv(Math.Clamp(value, 20, 128)), "dock"); }
    public int DockMagnify { get => Parsed.Dock.Magnify; set => SetRaw("magnify", value <= 100 ? "no" : Inv(value), "dock"); }
    public int DockOpacity { get => Parsed.Dock.Opacity; set => SetRaw("opacity", Inv(Math.Clamp(value, 0, 100)), "dock"); }
    public int DockMargin { get => Parsed.Dock.Margin; set => SetRaw("margin", Inv(Math.Clamp(value, 0, 60)), "dock"); }
    public uint DockBackground { get => Parsed.Dock.Colors.Background; set => SetRaw("background", Hex(value), "dock.colors"); }
    public uint DockText { get => Parsed.Dock.Colors.Text; set => SetRaw("text", Hex(value), "dock.colors"); }
    public uint DockIndicator { get => Parsed.Dock.Colors.Indicator; set => SetRaw("indicator", Hex(value), "dock.colors"); }
    public uint DockUrgent { get => Parsed.Dock.Colors.Urgent; set => SetRaw("urgent", Hex(value), "dock.colors"); }

    // ---- Behaviour
    public bool DockHideTaskbar { get => Parsed.Dock.HideTaskbar; set => SetBool("hide_taskbar", value, "dock"); }
    public bool DockShowRunning { get => Parsed.Dock.ShowRunning; set => SetBool("show_running", value, "dock"); }
    public bool DockClock { get => Parsed.Dock.Clock; set => SetBool("clock", value, "dock"); }

    public List<Option> DockOutputOptions
    {
        get
        {
            var list = new List<Option> { new("primary", L.T("Primary monitor")), new("*", L.T("All monitors")) };
            foreach (var o in OutputOptions.Where(o => o != "primary")) list.Add(new Option(o, o));
            if (!list.Any(o => o.Value == DockOutput)) list.Add(new Option(DockOutput, DockOutput));
            return list;
        }
    }

    public string DockOutput
    {
        get => Parsed.Dock.Outputs.Count == 0 ? "primary" : string.Join(", ", Parsed.Dock.Outputs);
        set
        {
            if (value == null || value == DockOutput) return; // null while the list of monitors is replaced
            Doc.SetAll("output", value == "primary" ? Array.Empty<string>() : value.Split(", "), "dock");
            Touch(nameof(DockOutput));
        }
    }

    // ---- Graphs
    private void SetDockGraph(string kind, bool on)
    {
        var list = BarConfig.AllGraphs.Where(g => g == kind ? on : Parsed.Dock.Graphs.Contains(g)).ToList();
        SetDockShared("graphs", list.Count == 0 ? "none" : string.Join(' ', list));
    }

    public bool DockGraphCpu { get => Parsed.Dock.Graphs.Contains("cpu"); set => SetDockGraph("cpu", value); }
    public bool DockGraphCpuFreq { get => Parsed.Dock.Graphs.Contains("cpufreq"); set => SetDockGraph("cpufreq", value); }
    public bool DockGraphCpuTemp { get => Parsed.Dock.Graphs.Contains("cputemp"); set => SetDockGraph("cputemp", value); }
    public bool DockGraphGpu { get => Parsed.Dock.Graphs.Contains("gpu"); set => SetDockGraph("gpu", value); }
    public bool DockGraphRam { get => Parsed.Dock.Graphs.Contains("ram"); set => SetDockGraph("ram", value); }
    public bool DockGraphNet { get => Parsed.Dock.Graphs.Contains("net"); set => SetDockGraph("net", value); }
    public bool DockGraphAudio { get => Parsed.Dock.Graphs.Contains("audio"); set => SetDockGraph("audio", value); }
    public int DockGraphWidth { get => Parsed.Dock.GraphWidth; set => SetRaw("graph_width", Inv(Math.Clamp(value, 40, 600)), "dock"); }

    // ---- Pinned programs
    private static List<TaskbarPins.Pin>? s_taskbarPins;

    public ObservableCollection<DockPinItem> DockPins { get; } = new();

    /// <summary>No "pin" lines: the dock shows what is pinned to the Windows taskbar.</summary>
    public bool DockPinsFromTaskbar => Parsed.Dock.Pins.Count == 0;

    public string DockPinsInfo => DockPinsFromTaskbar
        ? L.T("The dock shows the programs pinned to the Windows taskbar. Changing anything here gives it a list of its own.")
        : L.T("The dock has its own list, independent of the Windows taskbar.");

    private void RebuildDockPins()
    {
        DockPins.Clear();
        if (DockPinsFromTaskbar)
        {
            foreach (var p in s_taskbarPins ??= TaskbarPins.Read()) DockPins.Add(new DockPinItem(p.Name, p.Target, ShellIcon.Get(p.Target)));
        }
        else
        {
            foreach (var p in Parsed.Dock.Pins)
            {
                var path = TaskbarPins.Resolve(p.Target, Path);
                DockPins.Add(new DockPinItem(p.Name ?? System.IO.Path.GetFileNameWithoutExtension(path), p.Target, ShellIcon.Get(path)));
            }
        }
        OnPropertyChanged(nameof(DockPinsFromTaskbar));
        OnPropertyChanged(nameof(DockPinsInfo));
    }

    private void WritePins(IEnumerable<DockPinItem> pins)
    {
        Doc.SetAll("pin", pins.Select(p => TaskbarPins.ToConfigValue(p.Name, p.Target, Path)).ToList(), "dock");
        Touch(null);
        RebuildDockPins();
    }

    public void AddDockPin(string file) =>
        WritePins(DockPins.Append(new DockPinItem(System.IO.Path.GetFileNameWithoutExtension(file), file, null)));

    public void RemoveDockPin(DockPinItem pin) => WritePins(DockPins.Where(p => p != pin));

    public void MoveDockPin(DockPinItem pin, int by)
    {
        var list = DockPins.ToList();
        int from = list.IndexOf(pin), to = from + by;
        if (from < 0 || to < 0 || to >= list.Count) return;
        list.RemoveAt(from);
        list.Insert(to, pin);
        WritePins(list);
    }

    /// <summary>Back to the programs pinned to the Windows taskbar.</summary>
    public void UseTaskbarPins()
    {
        s_taskbarPins = null;
        WritePins(Array.Empty<DockPinItem>());
    }
}

public sealed record DockPinItem(string Name, string Target, ImageSource? Icon);

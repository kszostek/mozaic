using Mozaic.Core.Config;

namespace Mozaic.Tests;

public class DockConfigTests
{
    [Fact]
    public void DefaultsAndOlderConfigs()
    {
        foreach (var text in new[] { DefaultConfig.Text, "gaps inner 5" })
        {
            var cfg = ConfigParser.Parse(text);
            Assert.Empty(cfg.Errors);
            Assert.True(cfg.Dock.Enabled);
            Assert.True(cfg.Dock.HideTaskbar);
            Assert.Equal(DockConfig.AllGroups, cfg.Dock.Groups);
            Assert.Equal(170, cfg.Dock.Magnify);
            Assert.Empty(cfg.Dock.Pins); // = the pins of the Windows taskbar
            Assert.True(cfg.RestorePositions);
        }
    }

    [Fact]
    public void ParsesEveryOption()
    {
        var cfg = ConfigParser.Parse("""
            restore_positions no
            dock {
                groups tray, apps
                align center
                icon_size 40px
                magnify 200%
                opacity 30
                margin 4
                hide_taskbar no
                show_running no
                clock no
                output DISPLAY2
                pin "C:\Program Files\Notepad++\notepad++.exe" "Notepad++"
                pin "shell:AppsFolder\Claude_pzs8sxrjxfjjc!Claude"
                pin "dock\MobaXterm.lnk"
                tray_ignore "Some program.exe" other.exe
                graphs cpu net
                graph_width 90
                colors {
                    background #102030
                    text #ffffff
                    indicator #00ff00
                    urgent #ff0000
                }
            }
            """);
        Assert.Empty(cfg.Errors);
        var d = cfg.Dock;
        Assert.False(cfg.RestorePositions);
        Assert.Equal(new[] { "tray", "apps" }, d.Groups);
        Assert.False(d.ShowsGraphs); // the group is not shown
        Assert.Equal(("center", 40, 200, 30, 4), (d.Align, d.IconSize, d.Magnify, d.Opacity, d.Margin));
        Assert.False(d.HideTaskbar || d.ShowRunning || d.Clock);
        Assert.Equal(new[] { "DISPLAY2" }, d.Outputs);
        Assert.Equal(new[]
        {
            new DockPin(@"C:\Program Files\Notepad++\notepad++.exe", "Notepad++"),
            new DockPin(@"shell:AppsFolder\Claude_pzs8sxrjxfjjc!Claude"),
            new DockPin(@"dock\MobaXterm.lnk"),
        }, d.Pins);
        Assert.Equal(new[] { "Some program.exe", "other.exe" }, d.TrayIgnore);
        Assert.Equal(new[] { "cpu", "net" }, d.Graphs);
        Assert.Equal(0x102030u, d.Colors.Background);
        Assert.Equal(0x00FF00u, d.Colors.Indicator);
    }

    [Fact]
    public void OffAndMistakes()
    {
        Assert.False(ConfigParser.Parse("dock off").Dock.Enabled);
        Assert.False(ConfigParser.Parse("dock {\n enabled no\n}").Dock.Enabled);
        Assert.Equal(100, ConfigParser.Parse("dock {\n magnify no\n}").Dock.Magnify);
        Assert.Equal(300, ConfigParser.Parse("dock {\n magnify 900\n}").Dock.Magnify);
        Assert.Single(ConfigParser.Parse("dock {\n groups start weather\n}").Errors);
        Assert.Single(ConfigParser.Parse("dock {\n align left\n}").Errors);
        Assert.Single(ConfigParser.Parse("dock {\n pin\n}").Errors);
        Assert.Single(ConfigParser.Parse("dock {\n nonsense 1\n}").Errors);
    }

    [Fact]
    public void EditsPinsInPlace()
    {
        var doc = new ConfigDocument("""
            gaps inner 5
            dock {
                # my programs
                pin "a.lnk"
                pin "b.lnk" "B"
                icon_size 40
            }
            """);
        Assert.Equal(new[] { "\"a.lnk\"", "\"b.lnk\" \"B\"" }, doc.GetAll("pin", "dock"));
        doc.SetAll("pin", new[] { "\"b.lnk\" \"B\"", "\"c.lnk\"", "\"a.lnk\"" }, "dock");
        var lines = doc.Text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).ToList();
        Assert.Equal(lines.IndexOf("# my programs") + 1, lines.IndexOf("pin \"b.lnk\" \"B\""));
        Assert.Equal(new[] { "b.lnk", "c.lnk", "a.lnk" }, ConfigParser.Parse(doc.Text).Dock.Pins.Select(p => p.Target));
        Assert.Contains("icon_size 40", doc.Text);
        doc.SetAll("pin", Array.Empty<string>(), "dock");
        Assert.Empty(ConfigParser.Parse(doc.Text).Dock.Pins);

        // A config without a dock block gets one, colors included.
        var old = new ConfigDocument("gaps inner 5\n");
        old.SetAll("pin", new[] { "\"x.lnk\"", "\"y.lnk\"" }, "dock");
        old.Set("indicator", "#112233", "dock.colors");
        var cfg = ConfigParser.Parse(old.Text);
        Assert.Empty(cfg.Errors);
        Assert.Equal(new[] { "x.lnk", "y.lnk" }, cfg.Dock.Pins.Select(p => p.Target));
        Assert.Equal(0x112233u, cfg.Dock.Colors.Indicator);
    }
}

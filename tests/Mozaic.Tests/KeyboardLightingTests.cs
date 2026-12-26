using Mozaic.Core.Config;

namespace Mozaic.Tests;

public class KeyboardLightingTests
{
    // Scan codes of a US keyboard for the characters used here.
    private static int Us(int vk) => vk switch
    {
        'H' => 0x23, 'Q' => 0x10, 'X' => 0x2D, '1' => 0x02, '0' => 0x0B, 0xBF => 0x35, 0xC0 => 0x29, 0xDC => 0x2B, 0xDD => 0x1B, _ => 0,
    };

    [Theory]
    [InlineData('H', 47)]
    [InlineData('Q', 29)]
    [InlineData('X', 58)]
    [InlineData('1', 15)]
    [InlineData('0', 24)]
    [InlineData(0xBF, 66)]  // /
    [InlineData(0xC0, 14)]  // `
    [InlineData(0xDD, 40)]  // ]
    [InlineData(0x70, 2)]   // F1
    [InlineData(0x7B, 13)]  // F12
    [InlineData(0x26, 93)]  // up
    [InlineData(0x27, 96)]  // right
    [InlineData(0x60, 121)] // keypad 0
    [InlineData(0x63, 118)] // keypad 3
    [InlineData(0x69, 111)] // keypad 9
    [InlineData(0xAE, 124)] // volume down
    public void Leds_of_keys(int vk, int led) => Assert.Equal(new[] { led }, KeyboardLighting.LedsOf(vk, Us));

    [Fact]
    public void Keys_with_two_leds_or_none()
    {
        Assert.Equal(new[] { 54, 120 }, KeyboardLighting.LedsOf(0x0D, Us)); // Enter, also on the keypad
        Assert.Equal(new[] { 53, 97 }, KeyboardLighting.LedsOf(0xDC, Us));  // \ (ANSI) or the key next to Enter (ISO)
        Assert.Empty(KeyboardLighting.LedsOf(0x7C, Us));                    // F13
    }

    [Fact]
    public void The_place_of_a_key_follows_the_keyboard_layout()
    {
        // Y and Z change places on a German keyboard: "Z" has the scan code of the US "Y".
        Assert.Equal(new[] { 34 }, KeyboardLighting.LedsOf('Z', _ => 0x15));
    }

    [Fact]
    public void Colors_are_those_of_the_cheat_sheet()
    {
        var cfg = ConfigParser.Parse("""
            set $mod Alt
            bindsym $mod+h focus left
            bindsym $mod+1 workspace 1
            bindsym $mod+Shift+q kill
            mode "resize" {
                bindsym Escape mode "default"
            }
            """);
        var mod = KeyboardLighting.Colors(cfg, "default", Modifiers.Alt, Us);
        Assert.Equal(KeyboardLighting.LedColor(KeyboardLabels.Rgb(KeyCategory.Focus)), mod[47]);
        Assert.Equal(KeyboardLighting.LedColor(KeyboardLabels.Rgb(KeyCategory.Workspace)), mod[15]);
        Assert.Equal(KeyboardLighting.HeldModifier, mod[70]); // left Alt
        Assert.False(mod.ContainsKey(72));                    // AltGr is not $mod
        Assert.False(mod.ContainsKey(29));

        var shift = KeyboardLighting.Colors(cfg, "default", Modifiers.Alt | Modifiers.Shift, Us);
        Assert.Equal(KeyboardLighting.LedColor(KeyboardLabels.Rgb(KeyCategory.Window)), shift[29]);
        Assert.Equal(KeyboardLighting.HeldModifier, shift[55]);
        Assert.False(shift.ContainsKey(47));

        Assert.Single(KeyboardLighting.Colors(cfg, "resize", Modifiers.None, Us));
        Assert.Empty(KeyboardLighting.Colors(cfg, "default", Modifiers.Alt | Modifiers.Ctrl, Us)); // no shortcuts: no lights
    }

    [Fact]
    public void Led_colors_shine_fully_and_can_be_told_apart()
    {
        Assert.Equal(0u, KeyboardLighting.LedColor(0));
        Assert.Equal(0xFFFFFFu, KeyboardLighting.LedColor(0x808080));
        Assert.Equal(0x0C3EFFu, KeyboardLighting.LedColor(KeyboardLabels.Rgb(KeyCategory.Focus)));
        var colors = Enum.GetValues<KeyCategory>().Where(c => c != KeyCategory.Other)
            .Select(c => KeyboardLighting.LedColor(KeyboardLabels.Rgb(c))).Append(KeyboardLighting.HeldModifier).ToList();
        foreach (var c in colors) Assert.Equal(255u, Math.Max(c >> 16, Math.Max((c >> 8) & 255, c & 255)));
        for (int i = 0; i < colors.Count; i++)
            for (int j = 0; j < i; j++)
            {
                double D(int s) => (int)((colors[i] >> s) & 255) - (int)((colors[j] >> s) & 255);
                Assert.True(Math.Sqrt(D(16) * D(16) + D(8) * D(8) + D(0) * D(0)) > 40, $"{colors[i]:X6} and {colors[j]:X6}");
            }
    }

    [Theory]
    [InlineData("", true, true)] // not in the config: on, once the library is there
    [InlineData("keyboard_lights mod cheatsheet", true, true)]
    [InlineData("keyboard_lights on", true, true)]
    [InlineData("keyboard_lights mod", true, false)]
    [InlineData("keyboard_lights cheatsheet", false, true)]
    [InlineData("keyboard_lights off", false, false)]
    public void Option(string line, bool mod, bool sheet)
    {
        var cfg = ConfigParser.Parse(line);
        Assert.Empty(cfg.Errors);
        Assert.Equal((mod, sheet), (cfg.LightsOnMod, cfg.LightsOnCheatsheet));
    }

    [Fact]
    public void Library_is_taken_from_the_downloaded_zip()
    {
        var dir = Directory.CreateTempSubdirectory("mozaic-icue-").FullName;
        try
        {
            var zip = Path.Combine(dir, "iCUESDK_4.0.84.zip");
            using (var z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
                foreach (var name in new[] { "iCUESDK/redist/i386/iCUESDK_2019.dll", "iCUESDK/redist/x64/iCUESDK.x64_2019.dll", "iCUESDK/README.txt" })
                    using (var w = new StreamWriter(z.CreateEntry(name).Open())) w.Write(name);
            var config = Directory.CreateDirectory(Path.Combine(dir, "config")).FullName;
            Assert.Null(KeyboardLighting.FindLibrary(null, config, Path.Combine(dir, "missing")));
            var added = KeyboardLighting.AddLibrary(zip, config);
            Assert.Equal(Path.Combine(config, "iCUESDK.x64_2019.dll"), added);
            Assert.Equal("iCUESDK/redist/x64/iCUESDK.x64_2019.dll", File.ReadAllText(added!));
            Assert.Equal(added, KeyboardLighting.FindLibrary(null, config));
            Assert.Single(Directory.GetFiles(config));
            Assert.Null(KeyboardLighting.AddLibrary(Path.Combine(dir, "other.dll"), config));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Wrong_option_is_reported() => Assert.Single(ConfigParser.Parse("keyboard_lights sometimes").Errors);
}

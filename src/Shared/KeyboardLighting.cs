using System.IO;
using System.IO.Compression;
using Mozaic.Core.Config;

namespace Mozaic;

/// <summary>
/// What the keys of an RGB keyboard show: the same keys and colors as the cheat sheet. LEDs are numbered like
/// CorsairLedId_Keyboard of the iCUE SDK; those of the letter block name a place on the keyboard, not a character.
/// </summary>
public static class KeyboardLighting
{
    /// <summary>LED of each key of the letter block by scan code (the same on every keyboard layout).</summary>
    private static readonly Dictionary<int, int> s_byScanCode = Build(
        (0x29, 14, 1), (0x02, 15, 12), (0x10, 29, 12), (0x1E, 42, 9), (0x27, 51, 2), (0x2B, 53, 1),
        (0x56, 56, 1), (0x2C, 57, 10), (0x73, 79, 1));

    /// <summary>LED of the other keys by virtual key.</summary>
    private static readonly Dictionary<int, int> s_byVk = Build(
        (0x1B, 1, 1), (0x70, 2, 12), (0x08, 27, 1), (0x09, 28, 1), (0x14, 41, 1), (0x0D, 54, 1), (0x20, 71, 1),
        (0xA0, 55, 1), (0xA1, 67, 1), (0xA2, 68, 1), (0xA3, 75, 1), (0xA4, 70, 1), (0xA5, 72, 1), (0x5B, 69, 1),
        (0x5C, 73, 1), (0x5D, 74, 1), (0x2C, 84, 1), (0x91, 85, 1), (0x13, 86, 1), (0x2D, 87, 1), (0x24, 88, 1),
        (0x21, 89, 1), (0x2E, 90, 1), (0x23, 91, 1), (0x22, 92, 1), (0x26, 93, 1), (0x25, 94, 1), (0x28, 95, 1),
        (0x27, 96, 1), (0xAD, 100, 1), (0xB2, 101, 1), (0xB1, 102, 1), (0xB3, 103, 1), (0xB0, 104, 1), (0x90, 105, 1),
        (0x6F, 106, 1), (0x6A, 107, 1), (0x6D, 108, 1), (0x67, 109, 3), (0x6B, 112, 1), (0x64, 113, 3), (0x61, 116, 3),
        (0x6C, 119, 1), (0x60, 121, 1), (0x6E, 122, 1), (0xAF, 123, 1), (0xAE, 124, 1));

    private static Dictionary<int, int> Build(params (int Key, int Led, int Count)[] runs)
    {
        var map = new Dictionary<int, int>();
        foreach (var (key, led, count) in runs)
            for (int i = 0; i < count; i++) map.Add(key + i, led + i);
        return map;
    }

    /// <summary>The LEDs of a key: none for keys no keyboard has a light for, two for Enter (also on the keypad).</summary>
    /// <param name="scanCode">Scan code of a virtual key on the active keyboard layout.</param>
    public static IEnumerable<int> LedsOf(int vk, Func<int, int> scanCode)
    {
        if (s_byVk.TryGetValue(vk, out int led))
        {
            yield return led;
            if (vk == 0x0D) yield return 120;
        }
        else if (s_byScanCode.TryGetValue(scanCode(vk), out led))
        {
            yield return led;
            if (led == 53) yield return 97; // the same key on ISO keyboards, next to Enter
        }
    }

    /// <summary>
    /// LED → color (0xRRGGBB) for one layer of a binding mode, as in the cheat sheet: the shortcuts in the color of
    /// what they do and the modifiers that are held. Empty when the layer has no shortcuts.
    /// </summary>
    public static Dictionary<int, uint> Colors(MozaicConfig cfg, string mode, Modifiers mods, Func<int, int> scanCode)
    {
        var colors = new Dictionary<int, uint>();
        foreach (var (vk, b) in KeyboardLayout.BindingsFor(cfg, mode, mods))
        {
            uint color = LedColor(KeyboardLabels.Rgb(KeyboardLabels.Describe(b.Command).Category));
            foreach (int led in LedsOf(vk, scanCode)) colors[led] = color;
        }
        if (colors.Count == 0) return colors;
        foreach (int vk in new[] { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0x5B, 0x5C })
            if (KeyboardLayout.IsLayerModifier(vk, mods))
                foreach (int led in LedsOf(vk, scanCode)) colors.TryAdd(led, HeldModifier);
        return colors;
    }

    /// <summary>Lighter than on the screen: as an LED the accent color could not be told from the blue of "Focus".</summary>
    public static uint HeldModifier { get; } = LedColor(0x77C0F8);

    /// <summary>
    /// A screen color as an LED shows it. LEDs are linear while screen colors are gamma encoded, so sent unchanged
    /// they look pale; and the light of a key has no background to look dark against, so it always shines fully.
    /// </summary>
    public static uint LedColor(uint rgb)
    {
        double Linear(int shift)
        {
            double c = ((rgb >> shift) & 0xFF) / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        double r = Linear(16), g = Linear(8), b = Linear(0), max = Math.Max(r, Math.Max(g, b));
        if (max <= 0) return 0;
        uint Channel(double c) => (uint)Math.Round(c / max * 255);
        return (Channel(r) << 16) | (Channel(g) << 8) | Channel(b);
    }

    /// <summary>
    /// The iCUE SDK library. Its license does not allow passing it on, so it doesn't come with Mozaic: it is looked
    /// for in the folder of the config file and next to the program.
    /// </summary>
    public static string? FindLibrary(params string?[] folders)
    {
        foreach (var folder in folders)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
            try
            {
                if (Directory.EnumerateFiles(folder, LibraryPattern).Order(StringComparer.OrdinalIgnoreCase).LastOrDefault() is { } file) return file;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    /// <summary>
    /// Copies the library from the downloaded iCUE SDK (the zip file, or the DLL itself) into a folder.
    /// Returns its new path, or null when the file has no 64-bit library in it.
    /// </summary>
    public static string? AddLibrary(string file, string folder)
    {
        static bool IsLibrary(string name) => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(LibraryPattern, name);

        if (!file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            if (!IsLibrary(Path.GetFileName(file))) return null;
            var copy = Path.Combine(folder, Path.GetFileName(file));
            File.Copy(file, copy, overwrite: true);
            return copy;
        }
        using var zip = ZipFile.OpenRead(file);
        // Only the name of the entry is used, never its path.
        var entry = zip.Entries.Where(e => IsLibrary(e.Name)).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).LastOrDefault();
        if (entry == null) return null;
        var target = Path.Combine(folder, entry.Name);
        entry.ExtractToFile(target, overwrite: true);
        return target;
    }

    public const string LibraryPattern = "iCUESDK.x64*.dll";
    public const string DownloadPage = "https://github.com/CorsairOfficial/cue-sdk/releases/latest";
}

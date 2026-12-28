using System.Text.Json;
using Mozaic.Core.Config;
using Mozaic.Native;
using Mozaic.Platform;

namespace Mozaic.UI;

/// <summary>
/// Shows the cheat sheet on the keys of a Corsair keyboard: while $mod is held, while the cheat sheet is on the
/// screen, or both (keyboard_lights). The rest of the time the keyboard keeps the lighting set in iCUE.
/// </summary>
internal sealed class KeyboardLights
{
    private readonly WindowManager _wm;
    private readonly Cheatsheet _sheet;
    private IcueKeyboard? _keyboard;
    private bool _modHeld;
    private Modifiers _mods;
    private (MozaicConfig? Config, string? Mode, Modifiers Layer) _shown;
    private int _lit;

    public KeyboardLights(WindowManager wm, Cheatsheet sheet)
    {
        _wm = wm;
        _sheet = sheet;
        sheet.Changed += Update;
    }

    /// <summary>$mod must be watched for the lights.</summary>
    public bool WatchesModifier => _keyboard != null && _wm.Config.LightsOnMod;

    /// <summary>Connects or disconnects after the config was loaded (also finds a library that was added since).</summary>
    public void Configure()
    {
        var cfg = _wm.Config;
        string? library = cfg.LightsOnMod || cfg.LightsOnCheatsheet ? FindLibrary() : null;
        if (library != _keyboard?.LibraryPath)
        {
            _keyboard?.Dispose();
            _keyboard = library == null ? null : new IcueKeyboard(library);
            _shown = default;
            _lit = 0;
        }
        Update();
    }

    private string? FindLibrary() => KeyboardLighting.FindLibrary(Path.GetDirectoryName(_wm.ConfigPath), AppContext.BaseDirectory);

    public void SetModifiers(bool held, Modifiers mods)
    {
        (_modHeld, _mods) = (held, mods);
        Update();
    }

    /// <summary>Shows what fits the keys that are held, the binding mode and the cheat sheet right now.</summary>
    public void Update()
    {
        if (_keyboard == null) return;
        var cfg = _wm.Config;
        (MozaicConfig?, string?, Modifiers) show = default;
        if (!_wm.Paused && !_wm.PausedForGame("lights"))
        {
            if (cfg.LightsOnCheatsheet && _sheet.Shown is { } s) show = (cfg, s.Mode, s.Layer);
            else if (cfg.LightsOnMod && _modHeld) show = (cfg, _wm.Mode, _mods);
        }
        if (show == _shown) return;
        _shown = show;
        var colors = show.Item2 == null ? null : KeyboardLighting.Colors(cfg, show.Item2, show.Item3, ScanCode);
        _lit = colors?.Count ?? 0;
        _keyboard.Show(_lit == 0 ? null : colors); // a layer without shortcuts: leave the keyboard alone
    }

    private static int ScanCode(int vk)
    {
        const uint toScanCode = 0; // MAPVK_VK_TO_VSC
        var fg = User32.GetForegroundWindow();
        return (int)User32.MapVirtualKeyExW((uint)vk, toScanCode, User32.GetKeyboardLayout(fg != 0 ? WindowQuery.ThreadId(fg) : 0));
    }

    public void Dispose()
    {
        _keyboard?.Dispose();
        _keyboard = null;
    }

    /// <summary>get_keyboard_lights: for the settings app and the tests.</summary>
    public void Write(Utf8JsonWriter w)
    {
        var cfg = _wm.Config;
        w.WriteStartObject();
        w.WriteString("state", !cfg.LightsOnMod && !cfg.LightsOnCheatsheet ? "off" : _keyboard?.State ?? "no_library");
        w.WriteString("library", _keyboard?.LibraryPath);
        w.WriteNumber("lit", _lit);
        _keyboard?.Write(w);
        w.WriteEndObject();
    }
}

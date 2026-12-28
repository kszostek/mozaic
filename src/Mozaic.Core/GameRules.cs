using Mozaic.Core.Config;

namespace Mozaic.Core;

/// <summary>Decides whether the program that fills the screen is a game.</summary>
public static class GameRules
{
    // Where the shops install games.
    private static readonly string[] s_folders =
    {
        @"\steamapps\common\", @"\epic games\", @"\gog galaxy\games\", @"\gog games\", @"\xboxgames\", @"\riot games\",
        @"\ubisoft game launcher\games\", @"\ea games\", @"\origin games\", @"\battle.net games\",
    };

    /// <summary>What the config says about a program: a game, no game, or nothing (null).</summary>
    public static bool? FromConfig(GameModeConfig config, string exePath)
    {
        if (config.NotGames.Any(n => Same(n, exePath))) return false;
        if (config.Games.Any(n => Same(n, exePath))) return true;
        return null;
    }

    public static bool InGameFolder(string exePath) => s_folders.Any(f => exePath.Contains(f, StringComparison.OrdinalIgnoreCase));

    /// <summary>"game", "game.exe" and a full path all name C:\Games\game.exe.</summary>
    private static bool Same(string name, string exePath)
    {
        name = name.Replace('/', '\\');
        if (name.Contains('\\')) return name.Equals(exePath, StringComparison.OrdinalIgnoreCase);
        var file = exePath[(exePath.LastIndexOf('\\') + 1)..];
        return file.Length > 0 && (name.Equals(file, StringComparison.OrdinalIgnoreCase) || (name + ".exe").Equals(file, StringComparison.OrdinalIgnoreCase));
    }
}

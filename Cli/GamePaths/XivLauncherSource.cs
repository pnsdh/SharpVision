using System.Text.Json;

namespace SharpVision.Cli.GamePaths;

/// The game path configured in XIVLauncher (goatcorp/FFXIVQuickLauncher) and its forks,
/// and in XIVLauncher.Core (Linux / Steam Deck / macOS).
///   XIVLauncher (Windows): %APPDATA%\XIVLauncher\launcherConfigV3.json, "GamePath".
///                          Forks keep the same layout under their own folder
///                          (e.g. XIVLauncherCN), so every %APPDATA%\XIVLauncher* is read.
///   XIVLauncher.Core:      ~/.xlcore/launcher.ini (%APPDATA%\xlcore on Windows),
///                          "GamePath=...". When unset, the game goes in ~/.xlcore/ffxiv.
/// XIVLauncher's --roamingPath override can move the config elsewhere; that case is
/// not covered (the other sources may still find the game).
public sealed class XivLauncherSource : IGamePathSource
{
    public string Name => "XIVLauncher";

    public IEnumerable<string> FindCandidates()
    {
        var results = new List<string>();

        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (appData.Length > 0 && Directory.Exists(appData))
        {
            foreach (var dir in Directory.EnumerateDirectories(appData, "XIVLauncher*"))
                if (ReadJsonGamePath(Path.Combine(dir, "launcherConfigV3.json")) is { } path)
                    results.Add(path);
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var coreRoots = new List<string>();
        if (appData.Length > 0)
            coreRoots.Add(Path.Combine(appData, "xlcore"));
        if (home.Length > 0)
        {
            coreRoots.Add(Path.Combine(home, ".xlcore"));
            coreRoots.Add(Path.Combine(home, ".var", "app", "dev.goats.xivlauncher", ".xlcore")); // Flatpak
        }
        foreach (var root in coreRoots)
        {
            if (ReadIniGamePath(Path.Combine(root, "launcher.ini")) is { } path)
                results.Add(path);
            results.Add(Path.Combine(root, "ffxiv")); // default when GamePath is unset
        }

        return results;
    }

    private static string? ReadJsonGamePath(string file)
    {
        if (!File.Exists(file))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("GamePath", out var value)
                && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? ReadIniGamePath(string file)
    {
        if (!File.Exists(file))
            return null;
        try
        {
            foreach (var line in File.ReadLines(file))
            {
                int eq = line.IndexOf('=');
                if (eq > 0 && line.AsSpan(0, eq).Trim().Equals("GamePath", StringComparison.OrdinalIgnoreCase))
                    return line[(eq + 1)..].Trim();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        return null;
    }
}

using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SharpVision.Cli.GamePaths;

/// Steam installs, across every Steam library folder. Each library's app manifest
/// (appmanifest_{appid}.acf) names the game's actual folder ("installdir"); the
/// well-known folder names are also tried in case the manifest is missing.
public sealed class SteamSource : IGamePathSource
{
    // 39210: FINAL FANTASY XIV Online, 312060: its Free Trial.
    private static readonly string[] AppIds = { "39210", "312060" };

    private static readonly string[] KnownFolders =
    {
        "FINAL FANTASY XIV Online",
        "FINAL FANTASY XIV - A Realm Reborn",
    };

    public string Name => "Steam";

    public IEnumerable<string> FindCandidates()
    {
        var results = new List<string>();
        foreach (var lib in Libraries())
        {
            var steamapps = Path.Combine(lib, "steamapps");
            foreach (var appId in AppIds)
                if (ReadInstallDir(Path.Combine(steamapps, $"appmanifest_{appId}.acf")) is { } dir)
                    results.Add(Path.Combine(steamapps, "common", dir));
            foreach (var folder in KnownFolders)
                results.Add(Path.Combine(steamapps, "common", folder));
        }
        return results;
    }

    // Steam's own folder plus any extra library drives listed in libraryfolders.vdf.
    private static List<string> Libraries()
    {
        var steamRoots = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            if (Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Valve\Steam")?.GetValue("SteamPath") is string user)
                steamRoots.Add(user);
            if (Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam")?.GetValue("InstallPath") is string machine)
                steamRoots.Add(machine);
        }
        else
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (home.Length > 0)
            {
                steamRoots.Add(Path.Combine(home, ".steam", "steam"));
                steamRoots.Add(Path.Combine(home, ".local", "share", "Steam"));
            }
        }

        var libraries = new List<string>();
        foreach (var root in steamRoots.Where(r => r.Length > 0))
        {
            libraries.Add(root);
            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            try
            {
                if (File.Exists(vdf))
                    foreach (Match m in VdfValue("path").Matches(File.ReadAllText(vdf)))
                        libraries.Add(Unescape(m.Groups[1].Value));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
        return libraries;
    }

    private static string? ReadInstallDir(string manifest)
    {
        try
        {
            if (File.Exists(manifest) && VdfValue("installdir").Match(File.ReadAllText(manifest)) is { Success: true } m)
                return Unescape(m.Groups[1].Value);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        return null;
    }

    // VDF/ACF is a "key" "value" text format; this is all we need from it.
    private static Regex VdfValue(string key) =>
        new($"\"{Regex.Escape(key)}\"\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);

    private static string Unescape(string vdfString) => vdfString.Replace(@"\\", @"\");
}

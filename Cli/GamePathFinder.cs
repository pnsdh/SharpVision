using SharpVision.Cli.GamePaths;

namespace SharpVision.Cli;

/// A detected client: its sqpack folder and the sources that pointed to it.
public sealed record DetectedInstall(string SqpackPath, IReadOnlyList<string> Sources);

/// Auto-detects installed FFXIV clients (global/Steam/Korean/Chinese/Taiwan) for the
/// interactive picker by asking every IGamePathSource, then normalizing each candidate
/// to a real sqpack folder and merging duplicates. The region and languages are read
/// from each client's real data later (see InteractiveMenu), so only paths are returned
/// here. See the memory note "FFXIV client install paths" for each source's rationale.
public static class GamePathFinder
{
    // Order is priority: the picker lists installs in the order they are first found,
    // so the most specific signals (what is running, what a launcher is set to) come
    // before broad guesses. Add new sources here.
    private static readonly IGamePathSource[] Sources =
    {
        new LastUsedSource(),
        new RunningGameSource(),
        new XivLauncherSource(),
        new XivOnMacSource(),
        new SteamSource(),
        new UninstallRegistrySource(),
        new DefaultLocationSource(),
    };

    public static List<DetectedInstall> Find()
    {
        var found = new List<(string Path, List<string> Sources)>();

        foreach (var source in Sources)
        {
            List<string> candidates;
            try
            {
                candidates = source.FindCandidates().ToList();
            }
            catch (Exception)
            {
                // Detection is best-effort: a source that breaks (odd registry, corrupt
                // config) must not stop the others, and the user can still type a path.
                continue;
            }

            foreach (var candidate in candidates)
            {
                if (ToSqpack(candidate) is not { } sqpack)
                    continue;
                int i = found.FindIndex(f => PathEquals(f.Path, sqpack));
                if (i < 0)
                    found.Add((sqpack, new List<string> { source.Name }));
                else if (!found[i].Sources.Contains(source.Name))
                    found[i].Sources.Add(source.Name);
            }
        }

        return found.Select(f => new DetectedInstall(f.Path, f.Sources)).ToList();
    }

    /// Accepts an install root, its "game" folder or the sqpack folder itself, and returns
    /// the sqpack folder if it looks like a real one (has the base "ffxiv" repository).
    /// Shared by detection, the CLI path argument and the menu's manual entry.
    public static string? ToSqpack(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        try
        {
            path = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        foreach (var dir in new[] { path, Path.Combine(path, "sqpack"), Path.Combine(path, "game", "sqpack") })
        {
            if (string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(dir)), "sqpack", StringComparison.OrdinalIgnoreCase)
                && Directory.Exists(Path.Combine(dir, "ffxiv")))
                return Path.TrimEndingDirectorySeparator(dir);
        }
        return null;
    }

    private static bool PathEquals(string a, string b) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}

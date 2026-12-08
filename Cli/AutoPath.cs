namespace SharpVision.Cli;

/// Resolves the `auto` / `auto:<region>` placeholder that the command line accepts in
/// place of a sqpack path, using the same detection as the interactive picker:
///   auto           - the first detected install (last used, then running, launcher
///                    config, Steam, registry, default folders; see GamePathFinder).
///   auto:<region>  - the first detected install of that region (global, korean,
///                    simplified-chinese, traditional-chinese: the same names as the
///                    output folders and `diff <region>`). Probes each candidate's real
///                    data in order (~1s each) until one matches.
public static class AutoPath
{
    private const string Keyword = "auto";

    public static bool IsAutoSpec(string arg) =>
        arg.Equals(Keyword, StringComparison.OrdinalIgnoreCase)
        || arg.StartsWith(Keyword + ":", StringComparison.OrdinalIgnoreCase);

    /// Returns the chosen sqpack (with its probe when one was read, for reuse), or null
    /// after printing why nothing could be chosen.
    public static (string Path, LanguageDetection.Probe? Probe)? Resolve(string spec)
    {
        string? region = spec.Length > Keyword.Length ? spec[(Keyword.Length + 1)..].Trim().ToLowerInvariant() : null;
        if (region is { Length: 0 })
            region = null;
        if (region != null && !Region.KnownSlugs.Contains(region))
        {
            Style.Error($"Unknown region in '{spec}'. Use one of: {string.Join(", ", Region.KnownSlugs.Select(r => "auto:" + r))}.");
            return null;
        }

        var installs = GamePathFinder.Find();
        if (installs.Count == 0)
        {
            Style.Error("No FFXIV installation found automatically. Pass the sqpack folder path instead.");
            return null;
        }

        if (region == null)
        {
            var first = installs[0];
            Console.WriteLine($"Auto-detected: {first.SqpackPath}");
            Style.Hint($"  (found via {string.Join(", ", first.Sources)})");
            if (installs.Count > 1)
                Style.Hint($"  {installs.Count - 1} other install(s) found; use auto:<region> to pick one ({string.Join(", ", Region.KnownSlugs)}).");
            return (first.SqpackPath, null);
        }

        Console.WriteLine($"Looking for a {region} client...");
        foreach (var install in installs)
        {
            var probe = LanguageDetection.TryProbe(install.SqpackPath);
            if (probe != null && Region.Slug(probe.Codes) == region)
            {
                Console.WriteLine($"Auto-detected: {install.SqpackPath}");
                Style.Hint($"  (found via {string.Join(", ", install.Sources)})");
                return (install.SqpackPath, probe);
            }
        }

        Style.Error($"No {region} client found among the {installs.Count} detected install(s). Pass the sqpack folder path instead.");
        return null;
    }
}

namespace SharpVision.Cli.GamePaths;

/// Last resort: each client's default install folder, under both Program Files and the
/// root of every fixed drive (the game is often installed outside Program Files, e.g.
/// D:\SquareEnix\..., D:\FINAL FANTASY XIV - KOREA), plus the macOS default.
public sealed class DefaultLocationSource : IGamePathSource
{
    private static readonly string[][] WindowsInstalls =
    {
        new[] { "SquareEnix", "FINAL FANTASY XIV - A Realm Reborn" },             // Global
        new[] { "Steam", "steamapps", "common", "FINAL FANTASY XIV Online" },     // Global (Steam)
        new[] { "Steam", "steamapps", "common", "FINAL FANTASY XIV - A Realm Reborn" },
        new[] { "FINAL FANTASY XIV - KOREA" },                                    // Korean
        new[] { "SNDA", "FFXIV" },                                                // Simplified Chinese
        new[] { "USERJOY GAMES", "FINAL FANTASY XIV TC" },                        // Traditional Chinese (Taiwan)
    };

    public string Name => "default location";

    public IEnumerable<string> FindCandidates()
    {
        var results = new List<string>();

        // Most clients use Program Files (x86), but the Taiwan client uses 64-bit.
        var roots = new List<string>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        };
        if (OperatingSystem.IsWindows())
            foreach (var drive in DriveInfo.GetDrives())
                if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                    roots.Add(drive.RootDirectory.FullName);

        foreach (var root in roots.Where(r => r.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            foreach (var parts in WindowsInstalls)
                results.Add(Path.Combine(new[] { root }.Concat(parts).ToArray()));

        // macOS official client: a Wine bottle whose drive_c mirrors the Windows layout.
        // Best-effort (not verified on a Mac); the older short path is kept as well.
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS() && home.Length > 0)
        {
            var support = Path.Combine(home, "Library", "Application Support");
            results.Add(Path.Combine(support, "FINAL FANTASY XIV ONLINE", "Bottles", "published_Final_Fantasy",
                "drive_c", "Program Files (x86)", "SquareEnix", "FINAL FANTASY XIV - A Realm Reborn"));
            results.Add(Path.Combine(support, "FINAL FANTASY XIV"));
        }

        return results;
    }
}

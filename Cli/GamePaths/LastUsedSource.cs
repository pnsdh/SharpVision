namespace SharpVision.Cli.GamePaths;

/// The sqpack the user last picked in the interactive menu. It is listed first (and is
/// the picker's Enter default), and `auto` on the command line prefers it too, so
/// someone with several clients gets the one they actually use without choosing again.
public sealed class LastUsedSource : IGamePathSource
{
    public const string SourceName = "last used";

    public string Name => SourceName;

    public IEnumerable<string> FindCandidates() =>
        LastUsedPath.Load() is { } path ? new[] { path } : Array.Empty<string>();
}

/// Persists the last picked sqpack in %APPDATA%\SharpVision\last-sqpack.txt
/// (~/.config/SharpVision on Linux/macOS). Best-effort both ways: a missing, unreadable
/// or unwritable file just means nothing is remembered.
public static class LastUsedPath
{
    private static string? FilePath
    {
        get
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return appData.Length > 0 ? Path.Combine(appData, "SharpVision", "last-sqpack.txt") : null;
        }
    }

    public static string? Load()
    {
        try
        {
            if (FilePath is { } file && File.Exists(file))
                return File.ReadAllText(file).Trim() is { Length: > 0 } path ? path : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        return null;
    }

    public static void Save(string sqpackPath)
    {
        try
        {
            if (FilePath is not { } file)
                return;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, Path.GetFullPath(sqpackPath));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}

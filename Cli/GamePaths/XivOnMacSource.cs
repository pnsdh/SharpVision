using System.Diagnostics;

namespace SharpVision.Cli.GamePaths;

/// XIV on Mac (marzent/XIV-on-Mac), the common macOS launcher. It keeps the game path
/// in its user defaults (bundle id "dezent.XIV-on-Mac", key "GamePath"), defaulting to
/// ~/Library/Application Support/XIV on Mac/ffxiv. The defaults are a binary plist, so
/// they are read through macOS's own `defaults` tool rather than parsed here.
public sealed class XivOnMacSource : IGamePathSource
{
    public string Name => "XIV on Mac";

    public IEnumerable<string> FindCandidates()
    {
        var results = new List<string>();
        if (!OperatingSystem.IsMacOS())
            return results;

        if (ReadDefault("dezent.XIV-on-Mac", "GamePath") is { } configured)
            results.Add(configured);

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length > 0)
            results.Add(Path.Combine(home, "Library", "Application Support", "XIV on Mac", "ffxiv"));
        return results;
    }

    private static string? ReadDefault(string domain, string key)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("defaults")
            {
                ArgumentList = { "read", domain, key },
                RedirectStandardOutput = true,
                RedirectStandardError = true, // swallowed: "does not exist" when unset
                UseShellExecute = false,
            });
            if (process == null)
                return null;
            // Read both pipes asynchronously so the timeout below really bounds the wait
            // (a blocking ReadToEnd would wait for exit itself).
            var output = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(5000))
            {
                process.Kill();
                return null;
            }
            process.WaitForExit(); // flush the async readers
            var value = output.Result.Trim();
            // Exit code is non-zero when the key is not set (default location in use).
            return process.ExitCode == 0 && value.Length > 0 ? value : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }
}

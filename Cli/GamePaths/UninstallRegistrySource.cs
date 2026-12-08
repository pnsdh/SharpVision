using Microsoft.Win32;

namespace SharpVision.Cli.GamePaths;

/// Windows "installed apps" entries. The game keeps no dedicated install-path key, so
/// any uninstall entry whose DisplayName mentions "FINAL FANTASY XIV" is taken and its
/// InstallLocation used (covers the SE, Korean, Chinese and Taiwan installers alike).
public sealed class UninstallRegistrySource : IGamePathSource
{
    public string Name => "registry";

    public IEnumerable<string> FindCandidates()
    {
        var results = new List<string>();
        if (!OperatingSystem.IsWindows())
            return results;

        var locations = new (RegistryKey Hive, string Path)[]
        {
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.CurrentUser,  @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
        };

        foreach (var (hive, path) in locations)
        {
            using var key = hive.OpenSubKey(path);
            if (key == null)
                continue;

            foreach (var subName in key.GetSubKeyNames())
            {
                using var sub = key.OpenSubKey(subName);
                if (sub?.GetValue("DisplayName") is string name
                    && sub.GetValue("InstallLocation") is string loc
                    && loc.Length > 0
                    && name.Contains("FINAL FANTASY XIV", StringComparison.OrdinalIgnoreCase))
                    results.Add(loc);
            }
        }
        return results;
    }
}

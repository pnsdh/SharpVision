using System.ComponentModel;
using System.Diagnostics;

namespace SharpVision.Cli.GamePaths;

/// A running game client: the most certain signal there is, since it is the client the
/// user is actually playing. The executable lives at "{root}/game/ffxiv_dx11.exe".
public sealed class RunningGameSource : IGamePathSource
{
    public string Name => "running";

    public IEnumerable<string> FindCandidates()
    {
        var results = new List<string>();
        foreach (var process in Process.GetProcessesByName("ffxiv_dx11"))
        {
            using (process)
            {
                try
                {
                    if (process.MainModule?.FileName is { } exe && Path.GetDirectoryName(exe) is { } gameDir)
                        results.Add(gameDir);
                }
                // Access denied (e.g. the game runs elevated) or the process just exited.
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or NotSupportedException)
                {
                }
            }
        }
        return results;
    }
}

namespace SharpVision.Cli.GamePaths;

/// One way of discovering FFXIV installs (a launcher's config, Steam, the registry, ...).
/// To support a new launcher or store, implement this and add it to
/// GamePathFinder.Sources.
///
/// Sources only *suggest* paths: a candidate may be an install root, its "game" folder
/// or the sqpack folder itself, and need not exist. GamePathFinder normalizes,
/// validates and de-duplicates them, so a source can stay a dumb "where might it be"
/// list. "Nothing found" is an empty result, not an exception; an unexpected exception
/// only skips that source, so one broken source never hides the others.
public interface IGamePathSource
{
    /// Short label shown next to each detected install in the picker (e.g. "XIVLauncher").
    string Name { get; }

    IEnumerable<string> FindCandidates();
}

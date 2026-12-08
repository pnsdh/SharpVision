using SharpVision.Cli;

namespace SharpVision.Export;

/// Shared driver for an extraction pass: a progress bar, the parallelism policy,
/// per-item error isolation, and the disk-space short-circuit — all in one place,
/// so cross-cutting concerns (progress, disk guard, …) are wired here instead of in
/// every exporter. Each exporter supplies the items and the per-item work;
/// describe provides the log context when an item fails.
///
/// SoundExporter deliberately does NOT use this (it needs per-item output counts and
/// classified skip reasons) — see its remarks for the rationale and the conditions
/// under which it could be folded in later.
public static class ExportRun
{
    private static int _failures;

    /// Items that failed for good during this run (logged as they happened). Program
    /// turns a non-zero count into a distinct exit code so scripts can tell.
    public static int Failures => Volatile.Read(ref _failures);

    /// Logs a per-item failure and counts it (for exporters that detect a failure
    /// without an exception, e.g. an undecodable texture). Thread-safe.
    public static void Fail(string message)
    {
        Interlocked.Increment(ref _failures);
        Style.Error($"\n{message}");
    }

    /// Parallel pass over a collection. With <paramref name="countFailures"/> false,
    /// failures are logged but not counted, for a pass whose failures a later pass
    /// retries (the typed CSV pass, backed by the raw fallback).
    public static void ForEach<T>(string label, IReadOnlyList<T> items, Action<T> work, Func<T, string>? describe = null,
        bool countFailures = true)
    {
        using var progress = new Progress(label, items.Count);
        Parallel.ForEach(items, Parallelism.Options, item =>
        {
            progress.Tick();
            if (DiskGuard.Tripped) return;
            try { work(item); }
            catch (Exception ex) { Report(ex, label, describe?.Invoke(item), countFailures); }
        });
    }

    /// Parallel pass over the integer range [first, lastInclusive]. Avoids
    /// materializing the range as a collection (the icon id space is large).
    public static void For(string label, int first, int lastInclusive, Action<int> work, Func<int, string>? describe = null)
    {
        using var progress = new Progress(label, lastInclusive - first + 1);
        // long bounds: lastInclusive + 1 must not overflow for a range ending at int.MaxValue.
        Parallel.For((long)first, (long)lastInclusive + 1, Parallelism.Options, l =>
        {
            int i = (int)l;
            progress.Tick();
            if (DiskGuard.Tripped) return;
            try { work(i); }
            catch (Exception ex) { Report(ex, label, describe?.Invoke(i), countFailure: true); }
        });
    }

    /// Sequential pass, for small sets where parallelism isn't worth it.
    public static void Sequential<T>(string label, IReadOnlyList<T> items, Action<T> work, Func<T, string>? describe = null)
    {
        using var progress = new Progress(label, items.Count);
        foreach (var item in items)
        {
            progress.Tick();
            if (DiskGuard.Tripped) break;
            try { work(item); }
            catch (Exception ex) { Report(ex, label, describe?.Invoke(item), countFailure: true); }
        }
    }

    /// Out-of-disk stops the whole run (DiskGuard reports once at the end); any other
    /// failure is logged (and counted, unless a later pass retries it) and the pass
    /// continues with the next item. Public for exporters with their own loop.
    public static void Report(Exception ex, string label, string? context, bool countFailure)
    {
        if (DiskGuard.Trip(ex)) return;
        if (countFailure)
            Interlocked.Increment(ref _failures);
        Style.Error($"\n{context ?? label}: {(ex.InnerException ?? ex).Message}");
    }
}

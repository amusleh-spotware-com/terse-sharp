using System.Collections.Concurrent;

namespace TerseSharp.Core.Journal;

internal sealed class LooseHolds
{
    private readonly Lock gate = new();
    private readonly ConcurrentDictionary<string, LooseFile> held = new(PathBoundary.Comparer);

    private StampWatch? watch;
    private string? volume;
    private long turn;

    public int Count => held.Count;

    public long Follow(string path)
    {
        if (!JournalSupport.IsAvailable)
            return 0;

        lock (gate)
        {
            if (watch?.Touched() is { } touched)
                Drop(touched);
            else
                Restart(path);

            return ++turn;
        }
    }

    public FileWords? WordsOf(string path) => held.TryGetValue(path, out var file) ? file.Words : null;

    public void Hold(LooseFile file, long since)
    {
        var now = TimeProvider.System.GetUtcNow();

        if (!JournalSupport.IsAvailable || !file.Proof.IsSettledBefore(now))
            return;

        lock (gate)
        {
            if (since == turn && IsOnVolume(file.Path) && watch?.TryHold(file.Path, file.Proof) is true)
                held[file.Path] = file;
        }
    }

    private void Drop(IReadOnlyCollection<string> touched)
    {
        foreach (var path in touched)
            held.TryRemove(path, out _);
    }

    private void Restart(string path)
    {
        held.Clear();
        volume = Path.GetPathRoot(path);
        watch = JournalSupport.IsAvailable && Path.GetDirectoryName(path) is { } folder ? StampWatch.Start(folder) : null;
    }

    private bool IsOnVolume(string path) => string.Equals(Path.GetPathRoot(path), volume, StringComparison.OrdinalIgnoreCase);
}

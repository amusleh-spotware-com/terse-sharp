using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class StampLedger(string root)
{
    private const int ParallelFrom = 64;

    private readonly ConcurrentDictionary<string, FileStamp> recorded = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> unproven = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock gate = new();

    private StampWatch? watch;
    private bool isUnwatchable;

    public int Unproven => unproven.Count;

    public FileStamp this[string path]
    {
        set
        {
            recorded[path] = value;
            unproven[path] = 0;
        }
    }

    public bool ContainsKey(string path) => recorded.ContainsKey(path);

    public bool TryGetValue(string path, [MaybeNullWhen(false)] out FileStamp stamp) => recorded.TryGetValue(path, out stamp);

    public bool TryAdd(string path, FileStamp stamp) => recorded.TryAdd(path, stamp) && IsAsked(path);

    public bool TryUpdate(string path, FileStamp stamp, FileStamp previous) => recorded.TryUpdate(path, stamp, previous) && IsAsked(path);

    public void Remove(string path) => recorded.TryRemove(path, out _);

    public string[] Moved()
    {
        if (!JournalSupport.IsAvailable || isUnwatchable)
            return Reported(Checked([.. recorded.Keys]));

        lock (gate)
        {
            Follow();

            return unproven.IsEmpty ? [] : Reported(Settled(Checked([.. unproven.Keys])));
        }
    }

    private bool IsAsked(string path)
    {
        unproven[path] = 0;

        return true;
    }

    private void Follow()
    {
        if (JournalSupport.IsAvailable && watch?.Touched() is { } touched)
        {
            foreach (var path in touched)
                unproven[path] = 0;

            return;
        }

        watch = JournalSupport.IsAvailable ? StampWatch.Start(root) : null;
        isUnwatchable = watch is null;

        foreach (var path in recorded.Keys)
            unproven[path] = 0;
    }

    private StampCheck[] Checked(string[] paths) => paths.Length < ParallelFrom
        ? Array.ConvertAll(paths, Check)
        : [.. paths.AsParallel().Select(Check)];

    private StampCheck Check(string path) => recorded.TryGetValue(path, out var known) && known != FileStamp.Missing
        ? StampCheck.Of(path, known)
        : new(path, FileStamp.Missing, FileProof.Unproven, HasMoved: false);

    private StampCheck[] Settled(StampCheck[] checks)
    {
        var now = TimeProvider.System.GetUtcNow();

        foreach (var check in checks)
        {
            if (!check.HasMoved && IsHeld(check, now) && unproven.TryRemove(check.Path, out _) && !IsStill(check))
                unproven[check.Path] = 0;
        }

        return checks;
    }

    private bool IsHeld(StampCheck check, DateTimeOffset now) => check.Known == FileStamp.Missing
        || JournalSupport.IsAvailable && check.Proof.IsSettledBefore(now) && watch?.TryHold(check.Path, check.Proof) is true;

    private bool IsStill(StampCheck check) =>
        !recorded.TryGetValue(check.Path, out var known) || known == check.Known;

    private string[] Reported(StampCheck[] checks) =>
        [.. checks.Where(check => check.HasMoved && StampSweep.Tracked(check.Path, root)).Select(static check => check.Path)];
}

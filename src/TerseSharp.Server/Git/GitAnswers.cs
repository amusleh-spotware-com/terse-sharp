namespace TerseSharp.Server.Git;

internal readonly record struct ProvenAnswer(object Answer, int Weight, TreeTurn Turn, GitMarks Marks);

internal sealed class GitAnswers
{
    private const int MostEntries = 64;
    private const int MostWeight = 8 * 1024 * 1024;

    private readonly Lock gate = new();
    private readonly Dictionary<string, Entry> entries = [with(MostEntries, StringComparer.Ordinal)];
    private int weight;
    private long clock;

    public object? Find(string key, TreeTurn turn)
    {
        if (Held(key) is not { } held || !ReferenceEquals(held.Turn, turn) || !held.Marks.Hold())
            return null;

        return held.Answer;
    }

    public void Keep(string key, ProvenAnswer proven)
    {
        if (proven.Weight > MostWeight)
            return;

        lock (gate)
        {
            Drop(key);

            while (entries.Count >= MostEntries || weight + proven.Weight > MostWeight)
                Drop(entries.MinBy(static entry => entry.Value.Used).Key);

            entries[key] = new(proven, ++clock);
            weight += proven.Weight;
        }
    }

    private ProvenAnswer? Held(string key)
    {
        lock (gate)
        {
            if (!entries.TryGetValue(key, out var entry))
                return null;

            entries[key] = entry with { Used = ++clock };

            return entry.Proven;
        }
    }

    private void Drop(string key)
    {
        if (entries.Remove(key, out var dropped))
            weight -= dropped.Proven.Weight;
    }

    private readonly record struct Entry(ProvenAnswer Proven, long Used);

    public void Forget(string key)
    {
        lock (gate)
            Drop(key);
    }
}

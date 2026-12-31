namespace TerseSharp.Core;

internal static class HeldSlots
{
    private const int Added = -1;
    private const int Ranks = 5;

    public static int[] Matched(string root, IReadOnlyList<FileService.TextEdit> held, IReadOnlyList<FileService.TextEdit> passed)
    {
        var sides = new Sides(root, held, passed);
        int[] unmatched = [.. Enumerable.Repeat(Added, passed.Count)];

        return Enumerable.Range(1, Ranks).Aggregate(unmatched, (slots, rank) => Claimed(sides, slots, rank));
    }

    public static string? Stray(int held, IReadOnlyList<FileService.TextEdit> passed, int[] slots)
    {
        var stray = Enumerable.Range(0, slots.Length).FirstOrDefault(index => slots[index] is Added && !Addable(passed[index]), Added);

        return stray switch
        {
            Added => null,
            _ when passed[stray].Path is { Length: > 0 } path => string.Create(CultureInfo.InvariantCulture, $"edits= entry {stray + 1} corrects no held edit of '{path}' and carries no newText= to add one"),
            _ => string.Create(CultureInfo.InvariantCulture, $"edits= carried {passed.Count} corrections and the token holds {held} edit(s)"),
        };
    }

    private static bool Addable(FileService.TextEdit edit) => edit is { Path.Length: > 0, NewText: not null };

    private static int[] Claimed(Sides sides, int[] slots, int rank)
    {
        int[] claimed = [.. slots];

        for (var index = 0; index < claimed.Length; index++)
        {
            if (claimed[index] is Added)
                claimed[index] = sides.Free(claimed, index, rank);
        }

        return claimed;
    }

    private readonly record struct Sides(string Root, IReadOnlyList<FileService.TextEdit> Held, IReadOnlyList<FileService.TextEdit> Passed)
    {
        public int Free(int[] slots, int index, int rank)
        {
            for (var slot = 0; slot < Held.Count; slot++)
            {
                if (Rank(slot, index) == rank && (Array.IndexOf(slots, slot) < 0 || HeldCreations.Takes(Root, Held[slot], Passed[index])))
                    return slot;
            }

            return Added;
        }

        private int Rank(int slot, int index) => (Passed[index], SameFile(slot, index)) switch
        {
            ({ Path: null or "" }, _) => slot == index ? 1 : 0,
            ({ OldText: { Length: > 0 } anchor }, true) when string.Equals(anchor, Held[slot].OldText, StringComparison.Ordinal) => 2,
            (_, true) => slot == index ? 3 : 4,
            ({ NewText: null }, _) when slot == index && !Holds(index) => 5,
            _ => 0,
        };

        private bool Holds(int index)
        {
            for (var slot = 0; slot < Held.Count; slot++)
            {
                if (SameFile(slot, index))
                    return true;
            }

            return false;
        }

        private bool SameFile(int slot, int index) =>
            Held[slot].Path is { Length: > 0 } held
            && Passed[index].Path is { Length: > 0 } passed
            && PathBoundary.Comparer.Equals(Full(Root, held), Full(Root, passed));
    }

    public static string Full(string root, string path) => root.Length is 0 ? path : Path.GetFullPath(path, root);
}

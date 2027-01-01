namespace TerseSharp.Core.Git;

public sealed class GitMarks
{
    private readonly FileMark[] marks;

    private GitMarks(FileMark[] marks) => this.marks = marks;

    public static GitMarks? Of(IReadOnlyList<string> paths)
    {
        var marks = new FileMark[paths.Count];

        for (var index = 0; index < marks.Length; index++)
        {
            marks[index] = FileMark.Of(paths[index]);

            if (!marks[index].IsProven)
                return null;
        }

        return new(marks);
    }

    public GitMarks And(GitMarks other) => new([.. marks, .. other.marks]);

    public bool Hold()
    {
        foreach (var mark in marks)
        {
            if (!mark.Holds())
                return false;
        }

        return true;
    }

    public bool AreSettledBefore(DateTimeOffset moment)
    {
        foreach (var mark in marks)
        {
            if (!mark.IsSettledBefore(moment))
                return false;
        }

        return true;
    }

    public bool WereSettledBefore(DateTimeOffset moment) => AreSettledBefore(moment) && Array.TrueForAll(marks, mark => !mark.IsAbsent || mark.IsAbsentSince(moment));
}

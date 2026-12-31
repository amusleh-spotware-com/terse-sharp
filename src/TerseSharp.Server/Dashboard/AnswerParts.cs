namespace TerseSharp.Server.Dashboard;

internal readonly record struct AnswerPart(TextSize Returned, bool Clipped);

internal static class AnswerParts
{
    private const string Clipped = "\nnext: startLine=";
    private const int Ending = 2_000;

    public static AnswerPart[] Read(string answer, IReadOnlyList<string> heads)
    {
        int[] starts = [0, .. heads.Skip(1).Select(head => Start(answer, head)), answer.Length];
        var parts = new AnswerPart[heads.Count];
        var counted = default(TextSize);

        for (var index = 0; index < parts.Length; index++)
        {
            var part = answer.AsSpan(starts[index], Math.Max(0, starts[index + 1] - starts[index]));
            var until = index == parts.Length - 1 ? TextSize.Of(answer) : counted + TextSize.Of(part);

            parts[index] = new(until - counted, IsClipped(part));
            counted = until;
        }

        return parts;
    }

    private static bool IsClipped(ReadOnlySpan<char> part) => part[^Math.Min(Ending, part.Length)..].Contains(Clipped, StringComparison.Ordinal);

    private static int Start(string answer, string head) => answer.IndexOf($"\n{head}\n", StringComparison.Ordinal) is var at and >= 0 ? at + 1 : answer.Length;
}

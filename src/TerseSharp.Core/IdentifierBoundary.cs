namespace TerseSharp.Core;

internal static class IdentifierBoundary
{
    public static bool Splits(ReadOnlySpan<char> line, int start, ReadOnlySpan<char> head) =>
        start > 0 && Part(line[start - 1]) && Part(head[0]);

    public static bool Opens(ReadOnlySpan<char> line, ReadOnlySpan<char> prefix) =>
        line.StartsWith(prefix, StringComparison.Ordinal) && (prefix.Length == line.Length || !Splits(line, prefix.Length, line[prefix.Length..]));

    private static bool Part(char character) => character is '_' || char.IsLetterOrDigit(character);
}

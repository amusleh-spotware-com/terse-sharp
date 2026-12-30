using System.Text;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const string ChangeDirectory = "--chdir=";

    private static readonly string[] EmptyEnvironment = ["-", "-i", "--ignore-environment"];

    private static string? Enveloped(ReadOnlySpan<string> words)
    {
        var rest = words;
        var builder = new StringBuilder();

        while (Optional(rest) is > 0 and var width)
        {
            if (Folder(rest[..width]) is { } folder)
                builder.Append("cd ").Append(folder).Append(" && ");

            rest = rest[width..];
        }

        return rest is [not ['-', ..], ..] ? builder.AppendJoin(' ', rest).ToString() : null;
    }

    private static int Optional(ReadOnlySpan<string> words) => words switch
    {
        ["-C" or "--chdir" or "-u" or "--unset", _, ..] => 2,
        [var word, ..] when SetsEnvironment(word) => 1,
        _ => 0,
    };

    private static string? Folder(ReadOnlySpan<string> option) => option switch
    {
        ["-C" or "--chdir", var folder] => folder,
        [var word] when word.StartsWith(ChangeDirectory, StringComparison.Ordinal) => word[ChangeDirectory.Length..],
        _ => null,
    };

    private static bool SetsEnvironment(string word) =>
        IsAssignment(Bare(word)) || EmptyEnvironment.Contains(word, StringComparer.Ordinal) || word.StartsWith(ChangeDirectory, StringComparison.Ordinal);
}

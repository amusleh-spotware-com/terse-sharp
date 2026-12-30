using System.Text;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const string Continuation = "\\\n";

    private readonly record struct Cursor(int Index, char Quote, bool Commented);

    private static string Straightened(string command)
    {
        var builder = new StringBuilder(command.Length);
        var cursor = new Cursor(0, '\0', false);

        while (cursor.Index < command.Length)
        {
            var next = Advanced(command, cursor);

            if (!next.Commented && !Joins(command, cursor))
                builder.Append(command.AsSpan(cursor.Index, next.Index - cursor.Index));

            cursor = next;
        }

        return builder.ToString();
    }

    private static Cursor Advanced(string command, Cursor cursor) => command[cursor.Index] switch
    {
        '\n' => new Cursor(cursor.Index + 1, cursor.Quote, false),
        _ when cursor.Commented => cursor with { Index = cursor.Index + 1 },
        '\\' when cursor.Quote is not '\'' => cursor with { Index = Math.Min(command.Length, cursor.Index + 2) },
        '#' or '<' when cursor.Quote is '\0' => Skipping(command, cursor),
        var current => cursor with { Index = cursor.Index + 1, Quote = Quote(cursor.Quote, current) },
    };

    private static Cursor Skipping(string command, Cursor cursor)
    {
        if (Spanning(command, cursor.Index) is { } heredoc)
            return cursor with { Index = heredoc.Closed };

        return cursor with { Index = cursor.Index + 1, Commented = command[cursor.Index] is '#' && StartsWord(command, cursor.Index) };
    }

    private static bool Joins(string command, Cursor cursor) =>
        cursor is { Commented: false, Quote: not '\'' } && command.AsSpan(cursor.Index).StartsWith(Continuation, StringComparison.Ordinal);

    private static bool StartsWord(string command, int index) =>
        index is 0 || command[index - 1] is ' ' or '\t' or '\n' or ';' or '&' or '|' or '(';
}

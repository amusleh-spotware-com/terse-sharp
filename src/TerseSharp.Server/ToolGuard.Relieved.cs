using System.Buffers;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static readonly SearchValues<char> Unlinkable = SearchValues.Create("<\\(`#");
    private static readonly SearchValues<char> Joints = SearchValues.Create(";&|\n(){}`");

    private static GuardVerdict? Relieved(string command, string? cwd, int depth) =>
        Eased(command, cwd, depth) ?? (Unfolded(command) is { } unfolded ? Passing(unfolded, cwd, depth) ?? Eased(unfolded, cwd, depth) : null);

    private static GuardVerdict? Eased(string command, string? cwd, int depth) =>
        Passing(Unwritten(command), cwd, depth) ?? Passing(Unfed(command), cwd, depth) ?? Passing(Unstored(command), cwd, depth);

    private static GuardVerdict? Passing(string? command, string? cwd, int depth) =>
        command is not null && Decided(command, cwd, depth) is { Denied: false } allowed ? allowed : null;

    private static string? Unfed(string command) =>
        Without(command, Spanning, FeedsData) is var rest && rest.Length < command.Length ? rest : null;

    private static string Without(string command, Func<string, int, Heredoc?> opening, Func<string, int, Heredoc, bool> drops)
    {
        var text = command;
        var quote = '\0';

        for (var index = 0; index < text.Length; index++)
        {
            quote = Quote(quote, text[index]);

            if (quote is '\0' && opening(text, index) is { } heredoc)
                (text, index) = drops(text, index, heredoc) ? (Removed(text, index, heredoc), index - 1) : (text, heredoc.Closed - 1);
        }

        return text;
    }

    private static Heredoc? Spanning(string command, int index) =>
        command.AsSpan(index) is ['<', '<', not '<', ..] && (index is 0 || command[index - 1] is not '<')
            ? Sealable(command, index)
            : null;

    private static bool FeedsData(string command, int index, Heredoc heredoc)
    {
        var tail = command[heredoc.Delimited..heredoc.Lined];
        var owner = Owner(command, index);

        if (tail.AsSpan().ContainsAny(Unlinkable) || Closed('\0', tail) is not '\0')
            return false;

        return ReadsBodyAsData(owner) && !Shelled(Piped(tail));
    }

    private static string Owner(string command, int index)
    {
        var masked = Masked(Bodiless(command[..index]));
        var commented = masked.AsSpan(masked.LastIndexOf('\n') + 1).Contains('#');

        return commented ? string.Empty : command[(masked.AsSpan().LastIndexOfAny(Joints) + 1)..index];
    }

    private static string Piped(string tail)
    {
        var masked = Masked(tail).AsSpan();
        var chained = masked.IndexOf("&&", StringComparison.Ordinal);
        var linked = chained < 0 ? masked : masked[..chained];
        var ended = linked.IndexOf(';');

        return tail[..(ended < 0 ? linked.Length : ended)].Replace('|', ' ').Replace('&', ' ');
    }
}

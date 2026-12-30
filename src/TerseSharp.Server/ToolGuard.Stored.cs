namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static string? Unstored(string command) =>
        Without(command, Spanning, StoresData) is var rest && rest.Length < command.Length && !Runs(rest) ? rest : null;

    private static bool StoresData(string command, int index, Heredoc heredoc)
    {
        var tail = command[heredoc.Delimited..heredoc.Lined];
        var owner = Owner(command, index);

        if (tail.AsSpan().ContainsAny(Unlinkable) || Closed('\0', tail) is not '\0' || Shelled(Piped(tail)))
            return false;

        return Command(owner) is ["cat", ..] && StdoutFile(owner + Piped(tail)) is not null;
    }
}

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static readonly string[] ActingFlags =
        ["-delete", "-exec", "-execdir", "-ok", "-okdir", "-fprint", "-fprintf", "-fls", "-x", "-X", "--exec", "--exec-batch"];

    private static bool WritesPlainFile(string segment) =>
        IsTextRead(segment) && StdoutFile(segment) is not null && !Alters(segment, Command(segment));

    private static bool Alters(string segment, string[] command) =>
        RedirectsIntoSource(segment) || EditsSource(segment) || Mutates(segment, command);

    private static bool RedirectsIntoSource(string segment) => StdoutFile(segment) is { } target && IsDotNet(target);

    private static bool EditsSource(string segment) => TextKind(segment) is "Edit" && Covered(segment);

    private static bool Mutates(string segment, string[] command) => Driver(command[0]) switch
    {
        "find" or "fd" => Array.Exists(command, static token => ActingFlags.Contains(token, StringComparer.Ordinal)),
        "awk" => Covered(segment) && Array.Exists(AwkReaches, reach => segment.Contains(reach, StringComparison.Ordinal)),
        "tree" => Covered(segment) && Array.Exists(command, OutputsTree),
        _ => false,
    };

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

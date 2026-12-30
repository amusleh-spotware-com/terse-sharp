namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static readonly string[] ActingFlags =
        ["-delete", "-exec", "-execdir", "-ok", "-okdir", "-fprint", "-fprint0", "-fprintf", "-fls", "-x", "-X", "--exec", "--exec-batch"];

    private static bool WritesPlainFile(string segment) =>
        IsTextRead(segment) && StdoutFile(segment) is not null && !Alters(segment, Command(segment));

    private static bool Alters(string segment, string[] command) =>
        RedirectsAstray(segment) || EditsAstray(segment) || Mutates(segment, command);

    private static bool RedirectsAstray(string segment) => Files(segment).Exists(static redirect => !IsPlainName(redirect.Target));

    private static bool EditsAstray(string segment) =>
        TextKind(segment) is "Edit" && !(PathOperands(segment) is { Count: > 0 } operands && operands.TrueForAll(IsPlainName));

    private static bool IsPlainName(string name) => ShellWord.IsReadable(name) && !IsSourceName(name);

    private static bool Mutates(string segment, string[] command) => Driver(command[0]) switch
    {
        "find" or "fd" => Array.Exists(command, static token => ActingFlags.Contains(token, StringComparer.Ordinal)),
        "awk" => !PrintsWithAwk(segment, command),
        "sed" => !PrintsWithSed(command),
        "rg" => Array.Exists(command, static token => token.StartsWith("--pre", StringComparison.Ordinal) || token.StartsWith("--hostname-bin", StringComparison.Ordinal)),
        "tree" => Covered(segment) && Array.Exists(command, OutputsTree),
        _ => false,
    };
}

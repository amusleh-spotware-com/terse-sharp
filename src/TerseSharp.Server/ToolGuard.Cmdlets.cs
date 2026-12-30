namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static readonly string[] WriterCmdlets = ["set-content", "add-content", "out-file", "tee-object"];
    private static readonly string[] CmdletValues = ["-value", "-encoding", "-inputobject", "-width", "-variable", "-stream"];

    private static string? CmdletSource(string segment, string? cwd) =>
        CmdletTarget(Command(segment)) is { } target && WritesSource(target, cwd) ? target : null;

    private static string? CmdletTarget(string[] command)
    {
        if (command is not [var program, ..] || !WriterCmdlets.Contains(Driver(program), StringComparer.OrdinalIgnoreCase))
            return null;

        for (var index = 1; index < command.Length; index++)
        {
            if (CmdletValues.Contains(command[index], StringComparer.OrdinalIgnoreCase))
                index++;
            else if (!command[index].StartsWith('-'))
                return command[index];
        }

        return null;
    }

    private static IEnumerable<string> WriterOperands(string[] command) => command switch
    {
        [var program, .. var operands] when Driver(program) is "tee" => BeforeRedirects(operands).Where(static token => !token.StartsWith('-')),
        _ when CmdletTarget(command) is { } target => [target],
        _ => [],
    };
}

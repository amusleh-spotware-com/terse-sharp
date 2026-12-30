using System.Buffers;
using System.Text;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const string Continuation = "\\\n";

    private static readonly SearchValues<string> ProcessSubstitutions = SearchValues.Create(["<(", ">("], StringComparison.Ordinal);
    private static readonly string[] ContainerHosts = ["docker", "docker-compose", "podman", "wsl"];

    private static bool Containerized(string stage) =>
        Command(stage) is [var program, ..]
        && ContainerHosts.Contains(Driver(program), StringComparer.OrdinalIgnoreCase)
        && !stage.AsSpan().ContainsAny(ProcessSubstitutions);

    private static bool ReadsBodyAsData(string owner) =>
        Containerized(owner) || (Command(owner) is ["git", ..] && !Shelled(owner));

    private static string? Unfolded(string command)
    {
        if (!command.Contains(Continuation, StringComparison.Ordinal) || command.Contains("\\" + Continuation, StringComparison.Ordinal))
            return null;

        if (Masked(Without(command, Spanning, static (_, _, _) => true)).Contains('#'))
            return null;

        var unfolded = Straightened(command);

        return Array.Exists(Stages(unfolded), static stage => Containerized(stage.Text)) ? unfolded : null;
    }

    private static string Straightened(string command)
    {
        var builder = new StringBuilder(command.Length);
        var index = 0;

        while (index < command.Length)
        {
            var fold = Fold(command, index);

            builder.Append(command.AsSpan(index, fold - index));
            index = fold + Continuation.Length;
        }

        return builder.ToString();
    }

    private static int Fold(string command, int start)
    {
        for (var index = start; index < command.Length; index++)
        {
            if (command.AsSpan(index).StartsWith(Continuation, StringComparison.Ordinal))
                return index;

            index = Spanning(command, index) is { } heredoc ? heredoc.Closed - 1 : index;
        }

        return command.Length;
    }
}

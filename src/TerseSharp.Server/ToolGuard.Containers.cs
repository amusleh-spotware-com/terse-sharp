using System.Buffers;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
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
        if (!command.Contains(Continuation, StringComparison.Ordinal))
            return null;

        var unfolded = Straightened(command);

        return Array.Exists(Stages(unfolded), static stage => Containerized(stage.Text)) ? unfolded : null;
    }
}

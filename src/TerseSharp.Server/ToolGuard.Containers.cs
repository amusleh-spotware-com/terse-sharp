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

        return unfolded.Length < command.Length ? unfolded : null;
    }

    private static GuardVerdict Unstripped(string unfolded, string? cwd, int depth)
    {
        var verdict = OnBash(unfolded, cwd, depth);

        if (verdict.Rewrite is null)
            return verdict;

        var sheltered = Sheltered(unfolded);
        var whole = Blocking(Stages(sheltered), sheltered, cwd);

        return whole.Denied || verdict.Weight is not GuardWeight.Firm ? Unsheltered(whole) : verdict with { Reason = PartlyReplaced, Rewrite = null };
    }
}

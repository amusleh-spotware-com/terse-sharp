namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static void MaskBothStreams(char[] masked)
    {
        for (var index = 0; index + 1 < masked.Length; index++)
        {
            if (OpensBothStreams(masked.AsSpan(index)) && !EndsInOperator(masked.AsSpan(0, index)))
                masked[index] = 'x';
        }
    }

    private static bool OpensBothStreams(ReadOnlySpan<char> rest) => rest is ['&', '>', ..];

    private static bool EndsInOperator(ReadOnlySpan<char> before) => before is [.., '&' or '|' or ';' or '<' or '>'];

    private static bool NamesServedSource(string segment, string? cwd) =>
        Covered(segment) && (ScratchTarget(segment, cwd) is not { } target || Covered(segment.Replace(target, string.Empty, StringComparison.Ordinal)));

    private static string? ScratchTarget(string segment, string? cwd) =>
        WriteTarget(segment) is { } target && LiteralPath(cwd, target) is { } path && Untreed(path) ? target : null;

    private static string? LiteralPath(string? cwd, string target) =>
        target.AsSpan().ContainsAny(Expansions) ? null : Located(cwd, target);
}

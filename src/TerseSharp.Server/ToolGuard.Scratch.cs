namespace TerseSharp.Server;

public static partial class ToolGuard
{
    [ThreadStatic]
    private static string? session;

    private static bool IsScratch(string? path) =>
        path is not null && Path.IsPathFullyQualified(path) && ScratchFolder.Holds(path, session);

    private static bool InScratch(string operand, string? cwd) =>
        LiteralPath(cwd, Unredirected(operand)) is { } path && ScratchFolder.Holds(path, session);

    private static bool Scratched(string segment, string? cwd)
    {
        if (!IsTextRead(segment) || Unbound(segment) || !Files(segment).TrueForAll(file => InScratch(file.Target, cwd)))
            return false;

        return PathOperands(segment) is { Count: > 0 } operands
            ? operands.TrueForAll(operand => InScratch(operand, cwd))
            : Covered(segment) && ScratchFolder.Holds(cwd, session);
    }

    private static bool Reachable(string tool, string path) => tool is "Glob" or "Read" || !Untreed(path);
}

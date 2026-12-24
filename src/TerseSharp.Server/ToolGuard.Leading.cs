namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static readonly string[] DirectoryCommands = ["cd", "pushd", "popd"];

    private static bool Leading(string command)
    {
        var pipelines = Pipelines(command);
        var last = pipelines.FindLastIndex(static pipeline => Relocates(pipeline.Text));

        return last >= 0 && pipelines.GetRange(0, last + 1).TrueForAll(static pipeline => Unnested(pipeline.Text));
    }

    private static bool Relocates(string pipeline) => Array.Exists(DirectoryCommands, name => Mentions(pipeline, name));

    private static bool Unnested(string pipeline) =>
        Masked(pipeline) is var masked && masked.AsSpan().IndexOfAny(Unfollowable) < 0 && !Keyworded(masked);
}

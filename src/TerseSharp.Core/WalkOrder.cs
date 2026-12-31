namespace TerseSharp.Core;

internal sealed class WalkOrder(int count)
{
    private readonly List<string> ordered = [with(count)];

    public static string[] Of(PathIndex index, Func<ReadOnlySpan<char>, bool> isWanted)
    {
        List<WorkspacePath> kept = [];

        foreach (ref readonly var path in index.Paths)
        {
            if (isWanted(path.FullPath))
                kept.Add(path);
        }

        return Of([.. kept]);
    }

    public static string[] Of(ReadOnlySpan<WorkspacePath> kept)
    {
        var order = new WalkOrder(kept.Length);

        order.Folder(kept, 0);

        return [.. order.ordered];
    }

    private void Folder(ReadOnlySpan<WorkspacePath> held, int prefix)
    {
        var files = 0;

        while (files < held.Length && Child(held[files], prefix).IsEmpty)
            ordered.Add(held[files++].FullPath);

        for (var rest = held[files..]; !rest.IsEmpty;)
        {
            var first = FirstOfLastChild(rest, prefix);

            Folder(rest[first..], prefix + Child(rest[first], prefix).Length);
            rest = rest[..first];
        }
    }

    private static int FirstOfLastChild(ReadOnlySpan<WorkspacePath> held, int prefix)
    {
        var child = Child(held[^1], prefix);
        var first = held.Length - 1;

        while (first > 0 && Child(held[first - 1], prefix).SequenceEqual(child))
            first--;

        return first;
    }

    private static ReadOnlySpan<char> Child(in WorkspacePath path, int prefix)
    {
        var rest = path.RelativePath.AsSpan(prefix);

        return rest[..(rest.IndexOf(Path.DirectorySeparatorChar) + 1)];
    }
}

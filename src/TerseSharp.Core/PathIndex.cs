namespace TerseSharp.Core;

public readonly record struct WorkspacePath(string FullPath, string RelativePath)
{
    internal ContentSlot? Slot { get; init; }
}

public sealed class PathIndex
{
    private readonly WorkspacePath[] paths;
    private readonly Dictionary<string, ContentSlot?> slots;

    private PathIndex(WorkspacePath[] paths, Dictionary<string, ContentSlot?> slots)
    {
        this.paths = paths;
        this.slots = slots;
    }

    public int Count => paths.Length;

    public bool HoldsLinks { get; private init; }

    public ReadOnlySpan<WorkspacePath> Paths => paths;

    internal ReadOnlyMemory<WorkspacePath> Listed => paths;

    public bool Contains(string fullPath) => slots.ContainsKey(fullPath);

    public static PathIndex Build(string root) => Indexed(root, static _ => null);

    internal static PathIndex Rebuild(string root, PathIndex? previous) => Indexed(root, file => previous?.Slot(file) ?? new ContentSlot());

    internal void Forget(string fullPath) => Slot(fullPath)?.Forget();

    internal void Forget()
    {
        foreach (var path in paths)
            path.Slot?.Forget();
    }

    private ContentSlot? Slot(string fullPath) => slots.GetValueOrDefault(fullPath);

    private static PathIndex Indexed(string root, Func<string, ContentSlot?> slotOf)
    {
        var walked = PathWalk.Under(root);
        WorkspacePath[] paths = [.. walked.Files];
        Dictionary<string, ContentSlot?> slots = [with(paths.Length, StringComparer.OrdinalIgnoreCase)];

        foreach (ref var path in paths.AsSpan())
        {
            var slot = slotOf(path.FullPath);

            if (slots.TryAdd(path.FullPath, slot))
                path = path with { Slot = slot };
        }

        return new PathIndex(paths, slots) { HoldsLinks = walked.HoldsLinks };
    }
}

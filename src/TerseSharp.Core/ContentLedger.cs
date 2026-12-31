namespace TerseSharp.Core;

internal sealed class ContentLedger(string root)
{
    private readonly Lock gate = new();

    private PathIndex? followed;
    private ContentWatch? watch;

    public ContentWatch? Watch()
    {
        if (!JournalSupport.IsAvailable)
            return null;

        lock (gate)
            return watch = watch?.IsCurrent() is true ? watch : ContentWatch.Start(root);
    }

    public PathIndex Follow(PathIndex index)
    {
        Volatile.Write(ref followed, index);

        return index;
    }

    public bool Misplaces(string fullPath) =>
        Volatile.Read(ref followed) is { } index && index.Contains(fullPath) != File.Exists(fullPath) && !WorkspaceFiles.IsExcluded(fullPath, root);

    public void Changed(string fullPath) => Volatile.Read(ref followed)?.Forget(fullPath);

    public void Appeared(string fullPath)
    {
        if (Volatile.Read(ref followed) is { } index && !index.Contains(fullPath) && Directory.Exists(fullPath))
            index.Forget();
    }
}

namespace TerseSharp.Core;

internal sealed class ContentLedger
{
    private PathIndex? followed;

    public PathIndex Follow(PathIndex index)
    {
        Volatile.Write(ref followed, index);

        return index;
    }

    public void Changed(string fullPath) => Volatile.Read(ref followed)?.Forget(fullPath);

    public void Appeared(string fullPath)
    {
        if (Volatile.Read(ref followed) is { } index && !index.Contains(fullPath) && Directory.Exists(fullPath))
            index.Forget();
    }
}

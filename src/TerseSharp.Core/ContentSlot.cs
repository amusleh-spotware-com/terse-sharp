namespace TerseSharp.Core;

internal sealed class ContentSlot
{
    private ContentSketch? sketch;
    private int version;

    public int Version => Volatile.Read(ref version);

    public ContentSketch? Current => Volatile.Read(ref sketch) is { } held && held.Version == Version ? held : null;

    public void Publish(ContentSketch drawn) => Volatile.Write(ref sketch, drawn);

    public void Forget()
    {
        Interlocked.Increment(ref version);
        Volatile.Write(ref sketch, null);
    }

    public bool ProvesAbsence(string fullPath, SearchNeed need)
    {
        if (Current is not { } held || need.MayMatch(held))
            return false;

        if (FileProof.Of(fullPath) == held.Proof)
            return true;

        Forget();

        return false;
    }
}

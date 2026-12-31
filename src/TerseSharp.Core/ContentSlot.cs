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

    public bool ProvesAbsence(string fullPath, SearchNeed need, ContentWatch? watch = null) =>
        Current is { } held && !need.MayMatch(held) && Proves(fullPath, held, watch);

    public bool Proves(string fullPath, ContentSketch held, ContentWatch? watch) =>
        held.IsHeldBy(watch) || IsUnchanged(fullPath, held, watch);

    private bool IsUnchanged(string fullPath, ContentSketch held, ContentWatch? watch)
    {
        var since = JournalSupport.IsAvailable && watch is not null ? watch.Turn : 0;

        if (FileProof.Of(fullPath) != held.Proof)
        {
            Forget();

            return false;
        }

        if (JournalSupport.IsAvailable && watch?.TryHold(fullPath, held.Proof, this, since) is true)
            held.Held(watch);

        return true;
    }
}

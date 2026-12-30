namespace TerseSharp.Core;

internal readonly record struct SketchTicket(ContentSlot? Slot, int Version, FileProof Proof)
{
    public bool IsWanted => Slot is not null;

    public static SketchTicket For(WorkspacePath file)
    {
        if (file.Slot is not { Current: null } slot)
            return default;

        var version = slot.Version;
        var now = TimeProvider.System.GetUtcNow();
        var proof = FileProof.Of(file.FullPath);

        return proof.IsSettledBefore(now) ? new(slot, version, proof) : default;
    }

    public ContentSketch? Drawn(ReadOnlySpan<byte> content)
    {
        if (Slot is null)
            return null;

        using var canvas = SketchCanvas.For(content.Length);

        canvas.Mark(content);

        return Published(canvas.Finished());
    }

    public void Unmatchable() => Published([]);

    public ContentSketch Published(ulong[] words)
    {
        var sketch = new ContentSketch(Proof, Version, words);

        Slot?.Publish(sketch);

        return sketch;
    }
}

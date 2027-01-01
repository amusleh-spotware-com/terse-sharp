namespace TerseSharp.Core.Journal;

internal readonly record struct StampCheck(string Path, FileStamp Known, FileProof Proof, bool HasMoved)
{
    public static StampCheck Of(string path, FileStamp known) => JournalSupport.IsAvailable && WindowsFileStat.TryRead(path, out var proof) && proof.IsProven
        ? new(path, known, proof, proof.Written != known.Ticks)
        : new(path, known, FileProof.Unproven, StampSweep.Moved(path, known));
}

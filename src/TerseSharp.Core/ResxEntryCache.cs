using System.Runtime.ExceptionServices;
using System.Xml;

namespace TerseSharp.Core;

internal sealed class ResxEntryCache(long maxBytes = ResxEntryCache.MaxBytes)
{
    public const long MaxBytes = 64L * 1024 * 1024;

    private readonly Lock gate = new();
    private readonly Dictionary<string, Held> files = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly TextPool pool = new();
    private long bytes;
    private long uses;
    private int reads;

    public int Reads => Volatile.Read(ref reads);

    public ResxEntries[] Of(string[] paths, CancellationToken cancellationToken = default)
    {
        try
        {
            return paths is [var only] ? [Of(only)] : PathSweep.Parts(paths.Length, index => Of(paths[index]), cancellationToken);
        }
        catch (AggregateException failure)
        {
            ExceptionDispatchInfo.Throw(failure.InnerExceptions[0]);

            throw;
        }
    }

    public ResxEntries Of(string path)
    {
        var proof = FileProof.Settled(path);

        if (proof.IsProven && Known(path, proof) is { } known)
            return known;

        Interlocked.Increment(ref reads);

        if (Read(path) is not { } read)
            return new(null);

        if (proof.IsProven && FileProof.Of(path) == proof)
            Keep(path, read, proof);

        return read;
    }

    public void Forget(string path)
    {
        lock (gate)
            Drop(path);
    }

    private ResxEntries? Known(string path, FileProof proof)
    {
        lock (gate)
        {
            if (!files.TryGetValue(path, out var held) || held.Proof != proof)
                return null;

            held.Use(++uses);

            return held.Entries;
        }
    }

    private void Keep(string path, ResxEntries read, FileProof proof)
    {
        lock (gate)
        {
            Drop(path);
            files[path] = new(read, proof, ++uses);
            bytes += proof.Length;

            while (bytes > maxBytes)
                Drop(files.MinBy(static file => file.Value.Used).Key);
        }
    }

    private void Drop(string path)
    {
        if (files.Remove(path, out var held))
            bytes -= held.Proof.Length;
    }

    private ResxEntries? Read(string path)
    {
        try
        {
            using var content = PooledBytes.Read(path);
            using var text = DecodedText.Of(content.Span[ByteOrderMark.Detect(content.Span).Length..], FileEncoding.Detect(content.Span));

            return new(ResxReader.Read(text.Memory, pool));
        }
        catch (XmlException)
        {
            return new(null);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private sealed class Held(ResxEntries entries, FileProof proof, long used)
    {
        public ResxEntries Entries => entries;

        public FileProof Proof => proof;

        public long Used { get; private set; } = used;

        public void Use(long at) => Used = at;
    }
}

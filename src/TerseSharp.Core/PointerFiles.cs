using System.Collections.Concurrent;

namespace TerseSharp.Core;

public static class PointerFiles
{
    private const int MaxFiles = 256;

    private static readonly ConcurrentDictionary<string, Held> Known = new(PathBoundary.Comparer);

    public static async Task<string> ReadAsync(string path, CancellationToken cancellationToken)
    {
        var proof = FileProof.Of(path);

        if (Known.TryGetValue(path, out var held) && held.Proof == proof)
            return held.Content;

        var content = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);

        if (Known.Count >= MaxFiles)
            Known.Clear();

        if (proof.Identity is not 0 && proof.IsSettledBefore(TimeProvider.System.GetUtcNow()) && FileProof.Of(path) == proof)
            Known[path] = new(proof, content);

        return content;
    }

    private readonly record struct Held(FileProof Proof, string Content);
}

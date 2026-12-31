namespace TerseSharp.Core;

public sealed class FileMemo<TAnswer>
{
    private Held? held;

    public async Task<TAnswer> ReadAsync(string[] paths, string situation, Func<Task<TAnswer>> read)
    {
        var proofs = Array.ConvertAll(paths, FileProof.Of);

        if (Volatile.Read(ref held) is { } known && known.Answers(paths, situation, proofs))
            return known.Answer;

        var answer = await read().ConfigureAwait(false);

        if (AreSettled(paths, proofs))
            Volatile.Write(ref held, new(paths, situation, proofs, answer));

        return answer;
    }

    private static bool AreSettled(string[] paths, FileProof[] proofs)
    {
        var now = TimeProvider.System.GetUtcNow();

        for (var index = 0; index < paths.Length; index++)
        {
            var isHeld = proofs[index].IsProven ? proofs[index].Identity is not 0 && proofs[index].IsSettledBefore(now) : IsAbsent(paths[index]);

            if (!isHeld || FileProof.Of(paths[index]) != proofs[index])
                return false;
        }

        return true;
    }

    private static bool IsAbsent(string path) => OperatingSystem.IsWindows() && !Path.Exists(path);

    private sealed record Held(string[] Paths, string Situation, FileProof[] Proofs, TAnswer Answer)
    {
        public bool Answers(string[] paths, string situation, FileProof[] proofs) =>
            string.Equals(Situation, situation, StringComparison.Ordinal)
            && Paths.AsSpan().SequenceEqual(paths)
            && Proofs.AsSpan().SequenceEqual(proofs)
            && AreStillAbsent(paths, proofs);

        private static bool AreStillAbsent(string[] paths, FileProof[] proofs)
        {
            for (var index = 0; index < paths.Length; index++)
            {
                if (!proofs[index].IsProven && !IsAbsent(paths[index]))
                    return false;
            }

            return true;
        }
    }
}

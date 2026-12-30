using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class CompilationVariants
{
    private readonly ConcurrentDictionary<string, Compilation> enabled = new(StringComparer.Ordinal);

    public WidenedCompilation? Widened { get; private set; }

    public Compilation Enabled(PolicyAnalyzerIds wanted, Compilation compilation) =>
        enabled.GetOrAdd(wanted.Signature(), static (_, state) => state.wanted.Enabled(state.compilation), (wanted, compilation));

    public WidenedCompilation Widen(FileScope scope, PolicyAnalyzerIds wanted, CancellationToken cancellationToken)
    {
        var signature = wanted.Signature();

        return Widened is { } known && known.Answers(wanted, signature)
            ? known
            : Widened = WidenedCompilation.From(scope, wanted, signature, cancellationToken);
    }
}

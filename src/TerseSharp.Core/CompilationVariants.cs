using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class CompilationVariants
{
    private Variant? enabled;

    public WidenedCompilation? Widened { get; private set; }

    public Compilation Enabled(PolicyAnalyzerIds wanted, Compilation compilation)
    {
        var signature = wanted.Signature();
        var known = enabled is { } last && string.Equals(last.Signature, signature, StringComparison.Ordinal) ? last : enabled = new(signature, wanted.Enabled(compilation));

        return known.Compilation;
    }

    public WidenedCompilation Widen(FileScope scope, PolicyAnalyzerIds wanted, CancellationToken cancellationToken)
    {
        var signature = wanted.Signature();

        return Widened is { } known && known.Answers(wanted, signature)
            ? known
            : Widened = WidenedCompilation.From(scope, wanted, signature, cancellationToken);
    }

    private sealed record Variant(string Signature, Compilation Compilation);
}

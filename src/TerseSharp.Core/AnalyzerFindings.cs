using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed record AnalyzerFindings(PolicyOptions Options, string Path, PolicyFinding[] Found)
{
    private static readonly ConditionalWeakTable<Compilation, ConcurrentDictionary<SyntaxTree, AnalyzerFindings>> Judged = [];

    public static bool TryHeld(SemanticModel model, PolicyOptions options, string path, [NotNullWhen(true)] out PolicyFinding[]? found)
    {
        found = Judged.TryGetValue(model.Compilation, out var trees) && trees.TryGetValue(model.SyntaxTree, out var held) && held.IsFor(options, path) ? held.Found : null;

        return found is not null;
    }

    public PolicyFinding[] KeptFor(SemanticModel model)
    {
        Judged.GetOrAdd(model.Compilation, static _ => [])[model.SyntaxTree] = this;

        return Found;
    }

    private bool IsFor(PolicyOptions options, string path) =>
        ReferenceEquals(Options, options) && string.Equals(Path, path, StringComparison.Ordinal);
}

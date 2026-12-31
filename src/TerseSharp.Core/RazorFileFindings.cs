using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class RazorFileFindings
{
    private static readonly ConditionalWeakTable<Compilation, ConcurrentDictionary<string, Held>> Judged = [];

    public static RazorFinding[] Of(RazorContext context, Func<RazorContext, IEnumerable<RazorFinding>> judge)
    {
        if (context.Compilation is not { } compilation)
            return [.. judge(context)];

        var files = Judged.GetOrCreateValue(compilation);

        if (files.TryGetValue(context.FullPath, out var known) && known.IsOf(context))
            return known.Findings;

        RazorFinding[] found = [.. judge(context)];

        files[context.FullPath] = new(context.Document, context.Self, context.GeneratorRan, context.Scopes, context.Relative, found);

        return found;
    }

    private sealed record Held(RazorDocument Document, INamedTypeSymbol? Self, bool GeneratorRan, IReadOnlyList<string> Scopes, string Relative, RazorFinding[] Findings)
    {
        public bool IsOf(RazorContext asked) => ReferenceEquals(Document, asked.Document)
            && ReferenceEquals(Self, asked.Self)
            && GeneratorRan == asked.GeneratorRan
            && Relative.Equals(asked.Relative, StringComparison.Ordinal)
            && Scopes.SequenceEqual(asked.Scopes, StringComparer.Ordinal);
    }
}

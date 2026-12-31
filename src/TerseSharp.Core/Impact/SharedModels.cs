using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal static class SharedModels
{
    private const int KeptPerCompilation = 16;

    private static readonly ConditionalWeakTable<Compilation, ConcurrentDictionary<SyntaxTree, SemanticModel>> Held = [];

    public static SemanticModel ModelOf(this Compilation compilation, SyntaxTree tree)
    {
        var models = Held.GetOrAdd(compilation, static _ => []);

        if (models.TryGetValue(tree, out var known))
            return known;

        var model = compilation.GetSemanticModel(tree);

        return models.Count < KeptPerCompilation ? models.GetOrAdd(tree, model) : model;
    }
}

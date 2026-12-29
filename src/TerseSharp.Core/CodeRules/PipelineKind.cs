using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal sealed record PipelineFault(string Name, PipelineKind Kind);

internal sealed record PipelineKind(string Name, string Fix)
{
    private const string ReadNames = "read the names you need in the transform and pass a record of strings";

    private static readonly PipelineKind Collection = new("a collection", "wrap the items in a small array type that compares them one by one");

    private static readonly PipelineKind PlainClass = new("a class without value equality", "make the class a record");

    private static readonly PipelineKind SyntaxContext = new("a syntax context", ReadNames);

    private static readonly ImmutableArray<KeyValuePair<string, PipelineKind>> Held =
    [
        new("Microsoft.CodeAnalysis.ISymbol", new("a symbol", ReadNames)),
        new("Microsoft.CodeAnalysis.Compilation", new("the whole compilation", ReadNames)),
        new("Microsoft.CodeAnalysis.SemanticModel", new("a semantic model", ReadNames)),
        new("Microsoft.CodeAnalysis.SyntaxNode", new("a syntax node", ReadNames)),
        new("Microsoft.CodeAnalysis.Location", new("a location", "pass the file path, the TextSpan and the LinePositionSpan, and make the Location in the output")),
        new("Microsoft.CodeAnalysis.GeneratorSyntaxContext", SyntaxContext),
        new("Microsoft.CodeAnalysis.GeneratorAttributeSyntaxContext", SyntaxContext),
    ];

    private static readonly FrozenSet<string> Collections = FrozenSet.Create(
        StringComparer.Ordinal,
        "System.Collections.Generic.List`1",
        "System.Collections.Generic.Dictionary`2",
        "System.Collections.Generic.HashSet`1",
        "System.Collections.Immutable.ImmutableArray`1",
        "System.Collections.Immutable.ImmutableList`1",
        "System.Collections.Immutable.ImmutableHashSet`1",
        "System.Collections.Immutable.ImmutableDictionary`2");

    public static PipelineKind? Find(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol => Collection,
        INamedTypeSymbol named when Collections.Contains(RuleGuards.FullName(named)) => Collection,
        INamedTypeSymbol named when IsPlainClass(named) => PlainClass,
        _ => Held.FirstOrDefault(entry => RuleGuards.IsOrDerivesFrom(type, entry.Key)).Value,
    };

    private static bool IsPlainClass(INamedTypeSymbol type) =>
        type is { TypeKind: TypeKind.Class, IsRecord: false, IsAbstract: false, DeclaringSyntaxReferences.IsEmpty: false }
        && !ComparesValues(type);

    private static bool ComparesValues(INamedTypeSymbol type)
    {
        for (var current = type; current is { SpecialType: not SpecialType.System_Object }; current = current.BaseType)
        {
            if (current.GetMembers(nameof(Equals)).Any(static member => member.IsOverride))
                return true;
        }

        return type.AllInterfaces.Any(static contract => RuleGuards.IsNamed(contract, "System.IEquatable`1"));
    }
}

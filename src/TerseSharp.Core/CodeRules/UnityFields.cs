using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnityFields
{
    private const string List = "System.Collections.Generic.List`1";
    private const string FromList = "serialize a List<T> and fill this in Awake";
    private const string AsTicks = "store its Ticks in a long";

    private static readonly FrozenDictionary<string, string> Fixes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["System.Collections.Generic.Dictionary`2"] = "serialize two lists, keys and values, and fill the dictionary in Awake",
        ["System.Collections.Generic.HashSet`1"] = FromList,
        ["System.Collections.Generic.Queue`1"] = FromList,
        ["System.Collections.Generic.Stack`1"] = FromList,
        ["System.DateTime"] = AsTicks,
        ["System.TimeSpan"] = AsTicks,
        ["System.Guid"] = "store it as a string",
        ["System.Decimal"] = "store it as a double or a string",
        ["System.Object"] = "declare the concrete type",
        ["System.Nullable`1"] = "keep the value and a bool that says it is set",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Unity, [SyntaxKind.Attribute], Lost),
    ];

    private static ImmutableArray<RuleHit> Lost(SyntaxNode node, RuleContext context)
    {
        if (node is not AttributeSyntax attribute || !IsAsked(attribute) || StoredType(attribute) is not { } type)
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return IsServed(attribute, context) && FixFor(context.TypeOf(type)) is { } fix
            ? [new("[SerializeField] has no effect on " + RuleGuards.Shown(type) + ", Unity does not serialize it", fix)]
            : [];
    }

    private static bool IsAsked(AttributeSyntax attribute) =>
        IsNamed(attribute, "SerializeField")
        && !attribute.SyntaxTree.Options.PreprocessorSymbolNames.Contains("UNITY_6000_5_OR_NEWER", StringComparer.Ordinal)
        && attribute.FirstAncestorOrSelf<MemberDeclarationSyntax>()?.AttributeLists.SelectMany(static list => list.Attributes).Any(static other => IsNamed(other, "SerializeReference")) is false;

    private static bool IsNamed(AttributeSyntax attribute, string name) =>
        attribute.Name.GetLastToken().ValueText is var written && (written == name || written == name + "Attribute");

    private static TypeSyntax? StoredType(AttributeSyntax attribute) => attribute.Parent switch
    {
        AttributeListSyntax { Parent: FieldDeclarationSyntax field } => field.Declaration.Type,
        AttributeListSyntax { Target.Identifier.ValueText: "field", Parent: PropertyDeclarationSyntax property } => property.Type,
        _ => null,
    };

    private static bool IsServed(AttributeSyntax attribute, RuleContext context) =>
        UnityTypes.IsMemberOf(context.SymbolOf(attribute), "UnityEngine.SerializeField")
        && !RuleGuards.IsOrDerivesFrom(UnityTypes.Owner(attribute, context), "UnityEngine.ISerializationCallbackReceiver");

    private static string? FixFor(ITypeSymbol? type) => type switch
    {
        IArrayTypeSymbol { Rank: > 1 } => "use a flat array and compute the index",
        IArrayTypeSymbol array => FixForItem(array.ElementType),
        INamedTypeSymbol { TypeKind: TypeKind.Interface } contract => FixForInterface(contract),
        INamedTypeSymbol { TypeKind: TypeKind.Delegate } => "use a UnityEvent",
        INamedTypeSymbol named when RuleGuards.IsNamed(named, List) => FixForItem(named.TypeArguments[0]),
        INamedTypeSymbol named => Fixes.GetValueOrDefault(RuleGuards.FullName(named)),
        _ => null,
    };

    private static string? FixForItem(ITypeSymbol item) =>
        item is IArrayTypeSymbol || RuleGuards.IsNamed(item, List) ? "wrap the inner list in a [Serializable] class" : FixFor(item);

    private static string FixForInterface(INamedTypeSymbol contract) => RuleGuards.FullName(contract).StartsWith("System.Collections.", StringComparison.Ordinal)
        ? "declare it as a List<T> or an array"
        : "use [SerializeReference] for a plain class, or declare a component type";
}

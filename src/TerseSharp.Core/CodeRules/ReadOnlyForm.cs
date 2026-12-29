using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record ReadOnlyForm(string View, string Settled, string SettledType)
{
    private const string Generic = "System.Collections.Generic.";

    private static readonly FrozenDictionary<string, ReadOnlyForm> Known = new Dictionary<string, ReadOnlyForm>(StringComparer.Ordinal)
    {
        ["List"] = new("IReadOnlyList", "ImmutableArray", "System.Collections.Immutable.ImmutableArray`1"),
        ["Dictionary"] = new("IReadOnlyDictionary", "FrozenDictionary", "System.Collections.Frozen.FrozenDictionary`2"),
        ["HashSet"] = new("IReadOnlySet", "FrozenSet", "System.Collections.Frozen.FrozenSet`1"),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static GenericNameSyntax? Slot(TypeSyntax? type) => type switch
    {
        NullableTypeSyntax nullable => Slot(nullable.ElementType),
        QualifiedNameSyntax qualified => Slot(qualified.Right),
        GenericNameSyntax { Identifier.ValueText: "Task" or "ValueTask", TypeArgumentList.Arguments: [var inner] } => Slot(inner),
        GenericNameSyntax { Identifier.ValueText: "List" or "Dictionary" or "HashSet" } generic => generic,
        _ => null,
    };

    public static string? ViewOf(GenericNameSyntax slot, RuleContext context)
    {
        var name = slot.Identifier.ValueText;

        if (context.TypeOf(slot) is not INamedTypeSymbol type || !RuleGuards.IsNamed(type, Generic + name + "`" + type.Arity.ToString(CultureInfo.InvariantCulture)))
            return null;

        var view = Known[name].View;

        return (view is "IReadOnlySet" && !context.Resolves(Generic + "IReadOnlySet`1") ? "IReadOnlyCollection" : view) + slot.TypeArgumentList;
    }

    public static string Alternative(GenericNameSyntax slot, RuleContext context) =>
        Known[slot.Identifier.ValueText] is var form && context.Resolves(form.SettledType) ? ", or " + form.Settled + slot.TypeArgumentList + " when it never changes" : "";
}

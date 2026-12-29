using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ObsoleteMark
{
    private const string CompilerMarker = "not supported in this version of your compiler";

    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, ISymbol symbol, INamedTypeSymbol? type, RuleContext context)
    {
        var action = BanVerdict.Capped(BanIndex.For(context).Obsolete, context);

        if (action is PolicyAction.Off || IsInObsolete(node))
            return [];

        var hit = Marked(symbol) ?? (type is null ? null : Marked(type));

        return hit is null ? [] : [hit with { Action = action }];
    }

    private static RuleHit? Marked(ISymbol symbol)
    {
        var mark = symbol.GetAttributes().FirstOrDefault(static attribute => RuleGuards.IsNamed(attribute.AttributeClass, "System.ObsoleteAttribute"));

        if (mark is null)
            return null;

        var message = mark.ConstructorArguments is [{ Value: string text }, ..] ? PolicyBanEntries.OneLine(text) : null;

        return message?.Contains(CompilerMarker, StringComparison.Ordinal) is true
            ? null
            : new RuleHit("uses " + BanVerdict.Shown(symbol) + ", which is marked [Obsolete]" + DiagnosticOf(mark), message ?? "use the replacement its documentation names") { Shape = symbol.ContainingType?.Name + "." + symbol.Name };
    }

    private static string DiagnosticOf(AttributeData mark) =>
        mark.NamedArguments.FirstOrDefault(static argument => argument.Key is "DiagnosticId").Value.Value is string id ? " (" + id + ")" : "";

    private static bool IsInObsolete(SyntaxNode node) => node.Ancestors()
        .OfType<MemberDeclarationSyntax>()
        .SelectMany(static member => member.AttributeLists)
        .SelectMany(static list => list.Attributes)
        .Any(static attribute => attribute.Name.GetLastToken().ValueText is "Obsolete" or "ObsoleteAttribute");
}

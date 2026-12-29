using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WebAccess
{
    private const string Space = "Microsoft.AspNetCore.Authorization.";

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.WebSecurity, [SyntaxKind.Attribute], Judge)];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not AttributeSyntax { Parent.Parent: { } target } open || !IsCalled(open, "AllowAnonymous"))
            return [];

        var closed = target.ChildNodes().OfType<AttributeListSyntax>().SelectMany(static list => list.Attributes).FirstOrDefault(static other => IsCalled(other, "Authorize"));

        if (closed is null)
            return [];

        return context.Model is null || (IsOf(open, "AllowAnonymousAttribute", context) && IsOf(closed, "AuthorizeAttribute", context))
            ? [new("AllowAnonymous switches Authorize off on " + (context.DeclaredBy(target)?.Name ?? "this endpoint"), "remove [AllowAnonymous], or remove [Authorize] if everyone may call it")]
            : [];
    }

    private static bool IsCalled(AttributeSyntax attribute, string name)
    {
        var written = attribute.Name.GetLastToken().ValueText.AsSpan();

        return written.SequenceEqual(name) || (written.StartsWith(name, StringComparison.Ordinal) && written[name.Length..] is "Attribute");
    }

    private static bool IsOf(AttributeSyntax attribute, string name, RuleContext context) =>
        RuleGuards.IsOrDerivesFrom(context.SymbolOf(attribute)?.ContainingType, Space + name);
}

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WebMarkup
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.WebSecurity, [SyntaxKind.InvocationExpression], Raw),
        new(PolicyRule.WebSecurity, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Created),
        new(PolicyRule.WebSecurity, [SyntaxKind.InvocationExpression], Page),
    ];

    private static ImmutableArray<RuleHit> Raw(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Raw" }, ArgumentList.Arguments: [var html] } call)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return RuleGuards.IsOrDerivesFrom(context.SymbolOf(call)?.ContainingType, "Microsoft.AspNetCore.Mvc.Rendering.IHtmlHelper") && WebHtml.UnsafePart(html.Expression, context) is { } part
            ? [WebHtml.HitFor(part, "write " + RuleGuards.Shown(part) + " without Raw so it is encoded, or sanitize it first")]
            : [];
    }

    private static ImmutableArray<RuleHit> Created(SyntaxNode node, RuleContext context)
    {
        if (CreatedTypes.NameOf(node) is not "HtmlString" || CallArguments.ListOf(node) is not [var html])
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return RuleGuards.IsNamed(context.SymbolOf(node)?.ContainingType, "Microsoft.AspNetCore.Html.HtmlString") && WebHtml.UnsafePart(html.Expression, context) is { } part
            ? [WebHtml.HitFor(part, WebHtml.EncodeFix(part))]
            : [];
    }

    private static ImmutableArray<RuleHit> Page(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [var html, _, ..] given } call || CallSyntax.NameOf(call.Expression) is not ("Content" or "Text"))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return given.Skip(1).Any(argument => IsHtml(argument, context)) && IsResult(call, context) && WebHtml.BuiltPart(html.Expression, context) is { } part
            ? [WebHtml.HitFor(part, WebHtml.EncodeFix(part))]
            : [];
    }

    private static bool IsHtml(ArgumentSyntax argument, RuleContext context) =>
        context.ConstantOf(argument.Expression) is { HasValue: true, Value: string kind } && kind.StartsWith("text/html", StringComparison.OrdinalIgnoreCase);

    private static bool IsResult(InvocationExpressionSyntax call, RuleContext context) =>
        context.SymbolOf(call) is IMethodSymbol target && AspNetTypes.IsResult(target.ReturnType);
}

internal static class WebHtml
{
    public static RuleHit HitFor(ExpressionSyntax part, string fix) =>
        new("writes " + RuleGuards.Shown(part) + " into the page as HTML, script included", fix) { Advisory = true };

    public static string EncodeFix(ExpressionSyntax part) => "HtmlEncoder.Default.Encode(" + RuleGuards.Shown(part) + ")";

    public static ExpressionSyntax? UnsafePart(ExpressionSyntax html, RuleContext context) =>
        WebTexts.Values(html, context).FirstOrDefault(part => IsUnsafe(part, context));

    public static ExpressionSyntax? BuiltPart(ExpressionSyntax html, RuleContext context) =>
        UnsafePart(html, context) is { } part && (WebTexts.Parts(html, context).Length > 1 || WebInputs.IsFromRequest(part, context)) ? part : null;

    private static bool IsUnsafe(ExpressionSyntax part, RuleContext context) =>
        context.TypeOf(part) is { SpecialType: SpecialType.System_String or SpecialType.System_Object } && !IsOwnText(part) && !SafeMarkup.IsSafe(part, context);

    private static bool IsOwnText(ExpressionSyntax part) => part
        .DescendantNodesAndSelf()
        .OfType<InvocationExpressionSyntax>()
        .Select(static call => CallSyntax.NameOf(call.Expression))
        .Any(static name => name is "Serialize" or "ReadToEnd" or "ReadToEndAsync" or "ReadAllText" or "ReadAllTextAsync");
}

using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WebRedirects
{
    private const string LocalTest = "Microsoft.AspNetCore.Http.HttpResults.RedirectHttpResult";

    private static readonly FrozenSet<string> Names =
        FrozenSet.Create(StringComparer.Ordinal, "Redirect", "RedirectPermanent", "RedirectPreserveMethod", "RedirectPermanentPreserveMethod", "NavigateTo");

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.WebSecurity, [SyntaxKind.InvocationExpression], Judge)];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [var target, ..] } call || !Names.Contains(CallSyntax.NameOf(call.Expression)))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return WebTexts.UncheckedLead(target.Expression, context) is { } input && FixFor(call, RuleGuards.Shown(input), context) is { } fix
            ? [new("redirects to " + RuleGuards.Shown(input) + ", which the request chose, so a link can send the user to another site", fix)]
            : [];
    }

    private static string? FixFor(InvocationExpressionSyntax call, string input, RuleContext context) => context.SymbolOf(call)?.ContainingType switch
    {
        var owner when AspNetTypes.IsAny(owner, AspNetTypes.ControllerBase, WebBinding.PageModel) => "use LocalRedirect, which refuses an address of another site, or test Url.IsLocalUrl(" + input + ") first",
        { Name: "Results" or "TypedResults" } owner when AspNetTypes.IsDeclaredIn(owner, "Microsoft.AspNetCore.Http") => "use " + owner.Name + ".LocalRedirect, which refuses an address of another site",
        var owner when RuleGuards.IsOrDerivesFrom(owner, AspNetTypes.HttpResponse) => ResponseFix(input, context),
        var owner when RuleGuards.IsOrDerivesFrom(owner, "Microsoft.AspNetCore.Components.NavigationManager") => "navigate to it only when Uri.IsWellFormedUriString(" + input + ", UriKind.Relative) is true, else to NavigationManager.ToBaseRelativePath of it",
        _ => null,
    };

    private static string ResponseFix(string input, RuleContext context) => context.Resolves(LocalTest, "IsLocalUrl")
        ? "test RedirectHttpResult.IsLocalUrl(" + input + ") first"
        : "redirect only when it starts with one / and the next character is neither / nor a backslash";
}

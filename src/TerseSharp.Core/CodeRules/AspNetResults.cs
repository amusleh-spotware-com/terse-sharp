using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetResults
{
    private static readonly FrozenSet<string> Factories = FrozenSet.Create(
        StringComparer.Ordinal,
        "Accepted", "AcceptedAtAction", "AcceptedAtRoute", "BadRequest", "Bytes", "Challenge", "Conflict", "Content", "Created", "CreatedAtAction", "CreatedAtRoute",
        "File", "Forbid", "InternalServerError", "Json", "LocalRedirect", "NoContent", "NotFound", "Ok", "Page", "PartialView", "Problem", "Redirect", "RedirectToAction",
        "RedirectToPage", "RedirectToRoute", "SignIn", "SignOut", "StatusCode", "Stream", "Text", "Unauthorized", "UnprocessableEntity", "ValidationProblem", "View");

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.AspNetCore, [SyntaxKind.ExpressionStatement, SyntaxKind.ArrowExpressionClause], Dropped)];

    private static ImmutableArray<RuleHit> Dropped(SyntaxNode node, RuleContext context)
    {
        if (DroppedCall.ValueOf(node) is not { } made || !MayBeResult(made))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return AspNetTypes.IsResult(context.TypeOf(made))
            ? [new(RuleGuards.Shown(made) + " is created and never returned, so the client never sees it", "return " + RuleGuards.Shown(made) + " from the handler")]
            : [];
    }

    private static bool MayBeResult(ExpressionSyntax made) => made switch
    {
        InvocationExpressionSyntax call => Factories.Contains(CallSyntax.NameOf(call.Expression)),
        ObjectCreationExpressionSyntax created => LifetimeScope.TypeName(created.Type).EndsWith("Result", StringComparison.Ordinal),
        _ => false,
    };
}

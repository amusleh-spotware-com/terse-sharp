using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WebEntities
{
    private static readonly FrozenSet<string> Tracking = FrozenSet.Create(StringComparer.Ordinal, "Add", "AddAsync", "Update", "Attach");

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.WebSecurity, [SyntaxKind.InvocationExpression], Judge)];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: IdentifierNameSyntax entity }, ..] } call || !IsSavedAsSent(call, entity))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(entity) is IParameterSymbol sent && IsBoundWhole(sent, context) && IsTracked(context.SymbolOf(call)?.ContainingType)
            ? [new("saves " + sent.Name + " as the request sent it, so the caller sets every column", "take a request type with only the fields a caller may set, and copy them into a new " + sent.Type.Name) { Advisory = true }]
            : [];
    }

    private static bool IsSavedAsSent(InvocationExpressionSyntax call, IdentifierNameSyntax entity)
    {
        if (!Tracking.Contains(CallSyntax.NameOf(call.Expression)))
            return false;

        var scope = WebGuards.ScopeOf(call);

        return scope.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(static other => CallSyntax.NameOf(other.Expression).StartsWith("SaveChanges", StringComparison.Ordinal))
            && !scope.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(change => change.Left is MemberAccessExpressionSyntax { Expression: var changed } && OperandSyntax.AreSame(changed, entity));
    }

    private static bool IsBoundWhole(IParameterSymbol sent, RuleContext context) =>
        sent.Type.TypeKind is TypeKind.Class && WebBinding.IsBound(sent, context) && !BlazorTypes.Has(sent, "Microsoft.AspNetCore.Mvc.BindAttribute");

    private static bool IsTracked(ITypeSymbol? owner) =>
        AspNetTypes.IsAny(owner, "Microsoft.EntityFrameworkCore.DbSet`1", "Microsoft.EntityFrameworkCore.DbContext");
}

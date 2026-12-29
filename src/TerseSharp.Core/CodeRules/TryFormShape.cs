using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TryFormShape
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ExceptionFlow, [SyntaxKind.InvocationExpression], Parsed),
        new(PolicyRule.ExceptionFlow, [SyntaxKind.ElementAccessExpression], Looked),
    ];

    public static ImmutableArray<RuleHit> Parsed(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Parse" or "ParseExact" } access } call)
            return [];

        if (!IsExpected(call, "System.FormatException", context))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return TryForm(call, access, context) is { } form
            ? [new("calls " + RuleGuards.Shown(access) + " in a try that catches its failure", "use " + form)]
            : [];
    }

    private static ImmutableArray<RuleHit> Looked(SyntaxNode node, RuleContext context)
    {
        if (node is not ElementAccessExpressionSyntax { ArgumentList.Arguments: [var key] } element || IsWritten(element))
            return [];

        if (!IsExpected(element, "System.Collections.Generic.KeyNotFoundException", context))
            return [];

        if (context.Model is not null && !HasLookup(context.TypeOf(element.Expression)))
            return [];

        var lookup = RuleGuards.Shown(element.Expression) + ".TryGetValue(" + RuleGuards.Shown(key) + ", out var value)";

        return [new("reads " + RuleGuards.Shown(element) + " in a try that catches the missing key", "use " + lookup)];
    }

    private static bool IsWritten(ElementAccessExpressionSyntax element) =>
        element.Parent is AssignmentExpressionSyntax assignment && assignment.Left == element;

    private static bool HasLookup(ITypeSymbol? type) => type is not null
        && type.AllInterfaces.Append(type).Any(static candidate => !candidate.GetMembers("TryGetValue").IsEmpty);

    private static bool IsExpected(ExpressionSyntax risky, string failure, RuleContext context)
    {
        if (ExceptionSyntax.Guarding(risky).FirstOrDefault() is not { } guard)
            return false;

        return guard.Catches.Any(clause => Ignores(clause) && Handles(clause, guard, failure, context));
    }

    private static bool Handles(CatchClauseSyntax clause, TryStatementSyntax guard, string failure, RuleContext context) =>
        ExceptionSyntax.CatchesAll(clause, context)
            ? IsAlone(guard)
            : clause.Declaration is { } declared && ExceptionSyntax.Names(declared.Type, failure, context);

    private static bool Ignores(CatchClauseSyntax clause) =>
        clause.Filter is null && !CaughtValue.MayRethrow(clause) && !CaughtValue.IsRead(clause);

    private static bool IsAlone(TryStatementSyntax guard) => ExceptionSyntax.Within(guard.Block)
        .Count(static node => node is InvocationExpressionSyntax or ElementAccessExpressionSyntax or BaseObjectCreationExpressionSyntax or AwaitExpressionSyntax) is 1;

    private static string? TryForm(InvocationExpressionSyntax call, MemberAccessExpressionSyntax access, RuleContext context)
    {
        var name = "Try" + access.Name.Identifier.ValueText;
        var inside = call.FirstAncestorOrSelf<MethodDeclarationSyntax>()?.Identifier.ValueText;

        if (context.SymbolOf(call) is not IMethodSymbol { IsStatic: true } method || string.Equals(inside, name, StringComparison.Ordinal))
            return null;

        var shown = RuleGuards.Shown(access.Expression) + ".Try" + access.Name;
        var arguments = call.ArgumentList.Arguments;

        return method.ContainingType.GetMembers(name) switch
        {
            [] => null,
            var forms when arguments.Count == method.Parameters.Length && forms.Any(form => Mirrors(form, method)) =>
                shown + "(" + string.Join(", ", arguments.Select(static argument => RuleGuards.Shown(argument))) + ", out var value)",
            _ => shown + ", which answers false instead",
        };
    }

    private static bool Mirrors(ISymbol form, IMethodSymbol method) => form is IMethodSymbol mirrored
        && mirrored.Parameters.Length == method.Parameters.Length + 1
        && method.Parameters.All(parameter => SymbolEqualityComparer.Default.Equals(mirrored.Parameters[parameter.Ordinal].Type, parameter.Type));
}

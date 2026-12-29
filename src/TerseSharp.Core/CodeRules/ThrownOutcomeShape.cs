using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ThrownOutcomeShape
{
    private const string AsyncSuffix = "Async";

    private static readonly ImmutableArray<string> BrokenInvariants =
    [
        "System.ArgumentException",
        "System.InvalidOperationException",
        "System.NotSupportedException",
        "System.NotImplementedException",
        "System.OperationCanceledException",
    ];

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ErrorsAsResults, [SyntaxKind.ThrowStatement, SyntaxKind.ThrowExpression], Thrown),
    ];

    private static ImmutableArray<RuleHit> Thrown(SyntaxNode node, RuleContext context)
    {
        if (ExceptionSyntax.Created(node) is not { } created || Host(node) is not { } host)
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        if (context.DeclaredBy(host) is not IMethodSymbol method || IsDictated(method))
            return [];

        return context.TypeOf(created) is INamedTypeSymbol failure && IsOutcome(failure)
            ? [new(method.Name + " throws " + failure.Name + ", which its signature does not say", IsAction(method) ? "return the status result for it, such as NotFound()" : Returned(method.Name, context))]
            : [];
    }

    private static MethodDeclarationSyntax? Host(SyntaxNode node) => ExceptionSyntax.Around(node).Any(static ancestor => ancestor is CatchClauseSyntax)
        ? null
        : node.Ancestors().FirstOrDefault(static ancestor => ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax) as MethodDeclarationSyntax;

    private static bool IsOutcome(INamedTypeSymbol failure) =>
        !IsFrameworkType(RuleGuards.FullName(failure)) && !BrokenInvariants.Any(type => RuleGuards.IsOrDerivesFrom(failure, type));

    private static bool IsFrameworkType(string fullName) =>
        fullName.StartsWith("System.", StringComparison.Ordinal) || fullName.StartsWith("Microsoft.", StringComparison.Ordinal);

    private static bool IsAction(IMethodSymbol method) => method.DeclaredAccessibility is Accessibility.Public
        && RuleGuards.IsOrDerivesFrom(method.ContainingType, "Microsoft.AspNetCore.Mvc.ControllerBase");

    private static bool IsDictated(IMethodSymbol method) => method.IsOverride
        || method.ContainingType.AllInterfaces
            .Where(static contract => contract.DeclaringSyntaxReferences.IsEmpty)
            .SelectMany(static contract => contract.GetMembers())
            .Any(member => SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(member), method));

    private static string Returned(string method, RuleContext context)
    {
        var result = (method.EndsWith(AsyncSuffix, StringComparison.Ordinal) ? method[..^AsyncSuffix.Length] : method) + "Result";

        return context.Setting(PolicyRule.ErrorsAsResults, ErrorsAsResultsRule.ResultTypes) switch
        {
            { } known => "return a failed " + known + " instead",
            _ when context.Compiles(LanguageFeature.Union) => "return a value such as union " + result + "(Success, Failure)",
            _ when context.Compiles(LanguageFeature.ClosedType) => "return a closed record " + result + " with one sealed record for each outcome",
            _ when context.Compiles(LanguageFeature.Record) => "return an abstract record " + result + " with one sealed record for each outcome",
            _ => "return false from a Try method, or a type that holds the failure",
        };
    }
}

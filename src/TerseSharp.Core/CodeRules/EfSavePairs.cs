using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfSavePairs
{
    private const string Save = "SaveChanges";

    private static readonly FrozenSet<string> Hooks = FrozenSet.Create(StringComparer.Ordinal, "SavingChanges", "SavedChanges", "SaveChangesFailed", "SaveChangesCanceled", "ThrowingConcurrencyException");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.ClassDeclaration], Halved),
    ];

    private static ImmutableArray<RuleHit> Halved(SyntaxNode node, RuleContext context)
    {
        if (context.IsTest || node is not ClassDeclarationSyntax { BaseList: not null } declared)
            return [];

        var hooks = declared.Members.OfType<MethodDeclarationSyntax>().Where(IsWork).DistinctBy(static method => method.Identifier.ValueText).ToArray();

        if (hooks.Length is 0)
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return context.DeclaredBy(declared) is INamedTypeSymbol type ? [.. hooks.Where(method => IsAlone(method, type)).Select(method => Hit(method, type))] : [];
    }

    private static bool IsWork(MethodDeclarationSyntax method) => IsHook(method) && !Refuses(method) && !Forwards(method);

    private static bool IsHook(MethodDeclarationSyntax method) => method.Identifier.ValueText is Save
        ? method.Modifiers.Any(SyntaxKind.OverrideKeyword)
        : Hooks.GetAlternateLookup<ReadOnlySpan<char>>().Contains(EfOperators.StemOf(method.Identifier.ValueText));

    private static bool Refuses(MethodDeclarationSyntax method) =>
        method is { ExpressionBody.Expression: ThrowExpressionSyntax } or { Body.Statements: [ThrowStatementSyntax] };

    private static bool Forwards(MethodDeclarationSyntax method) => Returned(method) is InvocationExpressionSyntax call
        && string.Equals(CallSyntax.NameOf(call.Expression), method.Identifier.ValueText, StringComparison.Ordinal)
        && call.DescendantNodes().All(static inner => inner is not InvocationExpressionSyntax);

    private static ExpressionSyntax? Returned(MethodDeclarationSyntax method) => method switch
    {
        { ExpressionBody.Expression: var body } => body,
        { Body.Statements: [ReturnStatementSyntax only] } => only.Expression,
        _ => null,
    };

    private static bool IsAlone(MethodDeclarationSyntax method, INamedTypeSymbol type) => type.GetMembers(OtherOf(method)).IsEmpty
        && (method.Identifier.ValueText is Save ? EfNames.IsContext(type) : RuleGuards.IsOrDerivesFrom(type, "Microsoft.EntityFrameworkCore.Diagnostics.ISaveChangesInterceptor"));

    private static string OtherOf(MethodDeclarationSyntax method)
    {
        var name = method.Identifier.ValueText;
        var stem = EfOperators.StemOf(name);

        return stem.Length == name.Length ? name + "Async" : new string(stem);
    }

    private static RuleHit Hit(MethodDeclarationSyntax method, INamedTypeSymbol type)
    {
        var other = OtherOf(method);
        var skipped = other.Length > method.Identifier.ValueText.Length ? "an asynchronous" : "a synchronous";

        return new(type.Name + " overrides " + method.Identifier.ValueText + " and not " + other + ", so " + skipped + " save skips this code", "override " + other + " as well and share the work in one method") { At = method };
    }
}

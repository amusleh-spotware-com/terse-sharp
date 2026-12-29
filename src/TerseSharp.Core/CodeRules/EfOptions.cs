using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfPools
{
    private const string Hook = "OnConfiguring";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.InvocationExpression], Pooled),
    ];

    private static ImmutableArray<RuleHit> Pooled(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || CallSyntax.NameOf(call.Expression) is not ("AddDbContextPool" or "AddPooledDbContextFactory"))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return context.SymbolOf(call) is IMethodSymbol { TypeArguments: [.., var pooled] } && EfNames.IsContext(pooled) && Configures(pooled, context.Token)
            ? [new(pooled.Name + " sets its options in " + Hook + ", which throws for a pooled context", "move the options into the " + CallSyntax.NameOf(call.Expression) + " call and delete " + Hook)]
            : [];
    }

    private static bool Configures(ITypeSymbol? type, CancellationToken token) =>
        type is not null && (ConfiguresItself(type, token) || Configures(type.BaseType, token));

    private static bool ConfiguresItself(ITypeSymbol type, CancellationToken token) => type
        .GetMembers(Hook)
        .SelectMany(static hook => hook.DeclaringSyntaxReferences)
        .Any(declared => Changes(declared.GetSyntax(token)));

    private static bool Changes(SyntaxNode declared) => declared is MethodDeclarationSyntax { ParameterList.Parameters: [var options] } hook
        && !ExceptionSyntax.Mentions(hook, "IsConfigured")
        && hook.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Any(access => IsNamed(access.Expression, options.Identifier.ValueText));

    private static bool IsNamed(ExpressionSyntax target, string name) =>
        target is IdentifierNameSyntax found && string.Equals(found.Identifier.ValueText, name, StringComparison.Ordinal);
}

internal static class EfSilencedChanges
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.SimpleMemberAccessExpression], Silenced),
    ];

    private static ImmutableArray<RuleHit> Silenced(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "PendingModelChangesWarning", Parent: ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call } } || CallSyntax.NameOf(call.Expression) is not ("Ignore" or "Log"))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return EfNames.IsEf(context.SymbolOf(node))
            ? [new("PendingModelChangesWarning is silenced, so a model change without a migration reaches the database unseen", "drop the call and add the missing migration; a value that changes on every build, such as DateTime.Now in HasData, raises it too") { Advisory = true }]
            : [];
    }
}

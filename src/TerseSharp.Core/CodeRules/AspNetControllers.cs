using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetControllers
{
    private const string Suffix = "Async";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.AspNetCore, [SyntaxKind.ClassDeclaration], Hidden),
        new(PolicyRule.AspNetCore, [SyntaxKind.InvocationExpression], Misnamed),
    ];

    private static ImmutableArray<RuleHit> Hidden(SyntaxNode node, RuleContext context)
    {
        if (node is not ClassDeclarationSyntax { BaseList: not null, Parent: not TypeDeclarationSyntax } type || !type.Identifier.ValueText.EndsWith("Controller", StringComparison.Ordinal) || type.Modifiers.Any(SyntaxKind.PublicKeyword))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return context.DeclaredBy(type) is INamedTypeSymbol symbol && IsUnseen(symbol) && !IsExcused(context.Model, context)
            ? [new(symbol.Name + " is not public, so its routes answer 404", "declare " + symbol.Name + " public, and switch CA1515 off for controllers")]
            : [];
    }

    private static bool IsUnseen(INamedTypeSymbol type) =>
        type is { IsAbstract: false, IsGenericType: false, DeclaredAccessibility: not Accessibility.Public } && RuleGuards.IsOrDerivesFrom(type, AspNetTypes.ControllerBase);

    private static bool IsExcused(SemanticModel model, RuleContext context) => context.IsTest
        || model.Compilation.GetSymbolsWithName(static name => name.Contains("ControllerFeatureProvider", StringComparison.Ordinal), SymbolFilter.Type, context.Token).Any();

    private static ImmutableArray<RuleHit> Misnamed(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" }, ArgumentList.Arguments: [{ Expression: var action }] } }, ..] } call)
            return [];

        var name = CallSyntax.NameOf(action);

        if (CallSyntax.NameOf(call.Expression) is not "CreatedAtAction" || name.Length == Suffix.Length || !name.EndsWith(Suffix, StringComparison.Ordinal))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return RuleGuards.IsOrDerivesFrom(context.SymbolOf(call)?.ContainingType, AspNetTypes.ControllerBase) && !IsRenamed(action, context)
            ? [new(name + " is routed as " + name[..^Suffix.Length] + ", so CreatedAtAction finds no route", "pass \"" + name[..^Suffix.Length] + "\", or set SuppressAsyncSuffixInActionNames to false") { Advisory = true }]
            : [];
    }

    private static bool IsRenamed(ExpressionSyntax action, RuleContext context) => context.Model
        .GetMemberGroup(action, context.Token)
        .SelectMany(static method => method.GetAttributes())
        .Any(static attribute => RuleGuards.IsNamed(attribute.AttributeClass, "Microsoft.AspNetCore.Mvc.ActionNameAttribute"));
}

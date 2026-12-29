using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class GrainThreads
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.LibraryMisuse, [SyntaxKind.InvocationExpression], Left),
        new(PolicyRule.LibraryMisuse, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Timed),
    ];

    private static ImmutableArray<RuleHit> Left(SyntaxNode node, RuleContext context)
    {
        if (Freed(node) is not { } work || !HasBase(node) || IsHarmless(node))
            return [];

        return context.Model is null || (TaskTypes.IsWork(context.TypeOf(work)) && IsInGrain(node, context))
            ? [new("ConfigureAwait(false) leaves the grain, so the code after it runs beside other calls of the same grain", "await " + OperandSyntax.OneLine(work))]
            : [];
    }

    private static ExpressionSyntax? Freed(SyntaxNode node) =>
        node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait", Expression: var work }, ArgumentList.Arguments: [{ Expression: var flag }] } && flag.IsKind(SyntaxKind.FalseLiteralExpression)
            ? work
            : null;

    private static bool HasBase(SyntaxNode node) => node.FirstAncestorOrSelf<TypeDeclarationSyntax>() is ClassDeclarationSyntax { BaseList: not null };

    private static bool IsHarmless(SyntaxNode node) =>
        (node.Parent is AwaitExpressionSyntax { Parent: { } user } && EndsMethod(user)) || node.Ancestors().Any(IsPoolWork);

    private static bool EndsMethod(SyntaxNode user) => user switch
    {
        ReturnStatementSyntax or ArrowExpressionClauseSyntax => true,
        ExpressionStatementSyntax { Parent: BlockSyntax { Parent: MethodDeclarationSyntax } body } => body.Statements.Last() == user,
        _ => false,
    };

    private static bool IsPoolWork(SyntaxNode node) =>
        node is AnonymousFunctionExpressionSyntax { Parent: ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax start } } && CallSyntax.NameOf(start.Expression) is "Run";

    private static bool IsInGrain(SyntaxNode node, RuleContext context) =>
        node.FirstAncestorOrSelf<TypeDeclarationSyntax>() is { } declaration
        && context.DeclaredBy(declaration) is INamedTypeSymbol type
        && AspNetTypes.IsAny(type, "Orleans.Grain", "Orleans.IGrainBase", "Orleans.IGrain");

    private static ImmutableArray<RuleHit> Timed(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax created || !MayBeTimer(created) || !HasBase(node))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return AspNetTypes.IsAny(context.TypeOf(created), "System.Threading.Timer", "System.Timers.Timer") && IsInGrain(node, context)
            ? [new("the callback of this Timer runs outside the grain, beside its other calls", GrainTimer(context) + "(...), whose callback runs inside the grain")]
            : [];
    }

    private static bool MayBeTimer(BaseObjectCreationExpressionSyntax created) =>
        CreatedTypes.NameOf(created) is "Timer" || created is ImplicitObjectCreationExpressionSyntax { Parent: AssignmentExpressionSyntax };

    private static string GrainTimer(RuleContext context) =>
        context.Resolves("Orleans.GrainBaseExtensions", "RegisterGrainTimer") ? "this.RegisterGrainTimer" : "RegisterTimer";
}

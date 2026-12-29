using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WeakRandomShapes
{
    private const string Strong = "System.Security.Cryptography.RandomNumberGenerator";

    private const string Predictable = ", and its numbers can be predicted";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SecurityBasics, [SyntaxKind.InvocationExpression], Drawn),
    ];

    private static ImmutableArray<RuleHit> Drawn(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || CallSyntax.NameOf(call.Expression) is not ("NewGuid" or "Next" or "NextInt64" or "NextBytes" or "GetItems"))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(call) switch
        {
            IMethodSymbol { Name: "NextBytes" } when IsRandom(call, context) => Filled(call),
            IMethodSymbol { Name: "NewGuid", ContainingType: var owner } when RuleGuards.IsNamed(owner, "System.Guid") => Made(call, "Guid.NewGuid() makes ", ", and a GUID is unique but not secret", context),
            IMethodSymbol when IsRandom(call, context) && !IsPick(call, context) => Made(call, "System.Random makes ", Predictable, context),
            _ => [],
        };
    }

    private static ImmutableArray<RuleHit> Filled(InvocationExpressionSyntax call) =>
        call.ArgumentList.Arguments is [{ Expression: var buffer }] && SecretNames.IsKeyBytes(CallSyntax.NameOf(buffer))
            ? [new("System.Random fills " + CallSyntax.NameOf(buffer) + Predictable, "call RandomNumberGenerator.Fill(" + RuleGuards.Shown(buffer) + ")") { Advisory = true }]
            : [];

    private static ImmutableArray<RuleHit> Made(InvocationExpressionSyntax call, string source, string reason, RuleContext context)
    {
        var made = RandomFlow.ResultOf(call);
        var isText = context.TypeOf(made) is { SpecialType: SpecialType.System_String };
        var target = RandomFlow.TargetOf(made);

        return SecretNames.IsIssued(target, isText)
            ? [new(source + target + reason, "take it from " + Replacement(isText, context)) { Advisory = true }]
            : [];
    }

    private static bool IsRandom(InvocationExpressionSyntax call, RuleContext context) =>
        CallSyntax.ReceiverOf(call.Expression) is { } receiver && RuleGuards.IsNamed(context.TypeOf(receiver), "System.Random");

    private static bool IsPick(InvocationExpressionSyntax call, RuleContext context) =>
        call.Parent?.Parent?.Parent is ElementAccessExpressionSyntax item && context.TypeOf(item) is not { SpecialType: SpecialType.System_Char };

    private static string Replacement(bool isText, RuleContext context) => isText && context.Resolves(Strong, "GetHexString")
        ? "RandomNumberGenerator.GetHexString(32)"
        : "RandomNumberGenerator";
}

internal static class RandomFlow
{
    public static ExpressionSyntax ResultOf(ExpressionSyntax drawn)
    {
        SyntaxNode current = drawn;
        var result = drawn;

        while (current.Parent is { } parent && Carries(parent))
        {
            current = parent;
            result = current as ExpressionSyntax ?? result;
        }

        return result;
    }

    public static string TargetOf(ExpressionSyntax made) => made.Parent switch
    {
        EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax local } => local.Identifier.ValueText,
        EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax property } => property.Identifier.ValueText,
        AssignmentExpressionSyntax assignment => CallSyntax.NameOf(assignment.Left),
        ArrowExpressionClauseSyntax or ReturnStatementSyntax => MemberName(made),
        _ => "",
    };

    private static string MemberName(SyntaxNode made) => ValueShapes.MemberOf(made) switch
    {
        MethodDeclarationSyntax method when !made.Ancestors().Any(static outer => outer is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax) => method.Identifier.ValueText,
        PropertyDeclarationSyntax property => property.Identifier.ValueText,
        _ => "",
    };

    private static bool Carries(SyntaxNode outer) => outer switch
    {
        ArgumentListSyntax { Parent: InvocationExpressionSyntax call } => IsConversion(CallSyntax.NameOf(call.Expression)),
        ArgumentListSyntax { Parent: ObjectCreationExpressionSyntax { Type: PredefinedTypeSyntax } } => true,
        BinaryExpressionSyntax joined => joined.IsKind(SyntaxKind.AddExpression),
        InvocationExpressionSyntax or MemberAccessExpressionSyntax or ElementAccessExpressionSyntax or ObjectCreationExpressionSyntax => true,
        ParenthesizedExpressionSyntax or InterpolatedStringExpressionSyntax or LambdaExpressionSyntax or CastExpressionSyntax => true,
        ArgumentSyntax or BracketedArgumentListSyntax or InterpolationSyntax => true,
        _ => false,
    };

    private static bool IsConversion(string callee) => callee is "ToBase64String" or "ToHexString" or "GetBytes" or "Select" or "Concat" or "Join";
}

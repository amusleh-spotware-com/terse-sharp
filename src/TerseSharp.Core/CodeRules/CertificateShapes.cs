using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CertificateShapes
{
    private const string Errors = "System.Net.Security.SslPolicyErrors";

    private const string Repair = "return true only for SslPolicyErrors.None or for the thumbprint of the one certificate you trust";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SecurityBasics, [SyntaxKind.ParenthesizedLambdaExpression, SyntaxKind.AnonymousMethodExpression], Callback),
        new(PolicyRule.SecurityBasics, [SyntaxKind.MethodDeclaration], Method),
        new(PolicyRule.SecurityBasics, [SyntaxKind.SimpleMemberAccessExpression], Accepting),
    ];

    private static ImmutableArray<RuleHit> Callback(SyntaxNode node, RuleContext context)
    {
        if (node is not AnonymousFunctionExpressionSyntax callback || !OnlyAccepts(callback.ExpressionBody, callback.Block))
            return [];

        return context.Model is null || JudgesCertificates((context.ConvertedTypeOf(callback) as INamedTypeSymbol)?.DelegateInvokeMethod)
            ? [new("the certificate callback always returns true", Repair)]
            : [];
    }

    private static ImmutableArray<RuleHit> Method(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax { ParameterList.Parameters.Count: 4 } method || !OnlyAccepts(method.ExpressionBody?.Expression, method.Body))
            return [];

        return context.Model is null || JudgesCertificates(context.DeclaredBy(method) as IMethodSymbol)
            ? [new(method.Identifier.ValueText + " accepts every certificate", Repair)]
            : [];
    }

    private static ImmutableArray<RuleHit> Accepting(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "DangerousAcceptAnyServerCertificateValidator", Parent: not BinaryExpressionSyntax } || IsOnlyNamed(node))
            return [];

        return context.Model is null || context.SymbolOf(node) is IPropertySymbol { ContainingType.Name: "HttpClientHandler" }
            ? [new("DangerousAcceptAnyServerCertificateValidator accepts every certificate", "remove it, or " + Repair)]
            : [];
    }

    private static bool IsOnlyNamed(SyntaxNode node) =>
        node.FirstAncestorOrSelf<InvocationExpressionSyntax>() is { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } };

    private static bool JudgesCertificates(IMethodSymbol? method) =>
        method is { ReturnType.SpecialType: SpecialType.System_Boolean } && method.Parameters.Any(static parameter => RuleGuards.IsNamed(parameter.Type, Errors));

    private static bool OnlyAccepts(ExpressionSyntax? body, BlockSyntax? block) =>
        body is not null ? IsTrue(body) : block is not null && AlwaysReturnsTrue(block);

    private static bool AlwaysReturnsTrue(BlockSyntax block)
    {
        var own = block.DescendantNodes(static node => node is not AnonymousFunctionExpressionSyntax and not LocalFunctionStatementSyntax).ToArray();
        var returns = own.OfType<ReturnStatementSyntax>().ToArray();

        return returns.Length > 0 && returns.All(static exit => IsTrue(exit.Expression)) && !own.Any(Refuses);
    }

    private static bool Refuses(SyntaxNode node) =>
        node is ThrowStatementSyntax or ThrowExpressionSyntax
        || (node is InvocationExpressionSyntax call && TextChecks.IsCheckName(CallSyntax.NameOf(call.Expression)));

    private static bool IsTrue(ExpressionSyntax? value) => value is not null && OperandSyntax.Stripped(value).IsKind(SyntaxKind.TrueLiteralExpression);
}

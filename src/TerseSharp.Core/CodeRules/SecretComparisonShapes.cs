using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SecretComparisonShapes
{
    private const string Constant = "System.Security.Cryptography.CryptographicOperations";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SecurityBasics, [SyntaxKind.EqualsExpression, SyntaxKind.NotEqualsExpression], Compared),
        new(PolicyRule.SecurityBasics, [SyntaxKind.InvocationExpression], Sequenced),
    ];

    private static ImmutableArray<RuleHit> Compared(SyntaxNode node, RuleContext context)
    {
        if (node is not BinaryExpressionSyntax test || SecretOf(test, context) is not { } secret)
            return [];

        return context.Model is null || IsLeaky(test, context)
            ? [new("compares " + secret + " with " + test.OperatorToken.ValueText + ", which stops at the first different character", "compare the UTF-8 bytes of both with CryptographicOperations.FixedTimeEquals, after a null check") { Advisory = true }]
            : [];
    }

    private static ImmutableArray<RuleHit> Sequenced(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [var other] } call || CallSyntax.NameOf(call.Expression) is not "SequenceEqual" || CallSyntax.ReceiverOf(call.Expression) is not { } receiver)
            return [];

        if (!MacOrigins.IsMac(receiver, context) && !MacOrigins.IsMac(other.Expression, context))
            return [];

        return context.Model is null || context.Resolves(Constant)
            ? [new("compares an HMAC with SequenceEqual, which stops at the first different byte", "call CryptographicOperations.FixedTimeEquals with the same two values") { Advisory = true }]
            : [];
    }

    private static string? SecretOf(BinaryExpressionSyntax test, RuleContext context)
    {
        if (MacOrigins.IsMac(test.Left, context) || MacOrigins.IsMac(test.Right, context))
            return "an HMAC";

        var (left, right) = (NameOf(test.Left), NameOf(test.Right));

        return IsSameSetting(left, right) ? null : new[] { left, right }.FirstOrDefault(SecretNames.IsSecret);
    }

    private static bool IsLeaky(BinaryExpressionSyntax test, RuleContext context) =>
        StringOperands.AreCompared(test.Left, test.Right, context) && IsVariable(test, context) && context.Resolves(Constant);

    private static bool IsVariable(BinaryExpressionSyntax test, RuleContext context) =>
        !context.ConstantOf(test.Left).HasValue && !context.ConstantOf(test.Right).HasValue;

    private static bool IsSameSetting(string left, string right) =>
        left.Equals(right, StringComparison.OrdinalIgnoreCase) || IsRevision(left) || IsRevision(right);

    private static bool IsRevision(string name) => name is "value" || SecretNames.IsRevision(name);

    private static string NameOf(ExpressionSyntax side) => CallSyntax.NameOf(OperandSyntax.Stripped(side)).TrimStart('_');
}

internal static class MacOrigins
{
    private const int Deepest = 3;

    public static bool IsMac(ExpressionSyntax value, RuleContext context) =>
        Hashes(value, context, 0).Any(call => context.Model is null || IsKeyed(call, context));

    private static IEnumerable<InvocationExpressionSyntax> Hashes(ExpressionSyntax value, RuleContext context, int depth) => depth > Deepest ? [] : OperandSyntax.Stripped(value) switch
    {
        IdentifierNameSyntax name when LocalOrigins.ValueOf(name, context) is { } origin => Hashes(origin, context, depth + 1),
        InvocationExpressionSyntax call when CallSyntax.NameOf(call.Expression) is "ComputeHash" or "HashData" => [call],
        InvocationExpressionSyntax call when IsWritten(CallSyntax.NameOf(call.Expression)) => Sources(call).SelectMany(source => Hashes(source, context, depth + 1)),
        _ => [],
    };

    private static bool IsWritten(string name) => name
        is "ToHexString" or "ToHexStringLower" or "ToBase64String" or "EncodeToString" or "ToString" or "Replace"
        or "ToLowerInvariant" or "ToUpperInvariant" or "ToLower" or "ToUpper" or "TrimEnd" or "AsSpan";

    private static ImmutableArray<ExpressionSyntax> Sources(InvocationExpressionSyntax call)
    {
        var given = call.ArgumentList.Arguments.Select(static argument => argument.Expression);

        return CallSyntax.ReceiverOf(call.Expression) is { } receiver ? [receiver, .. given] : [.. given];
    }

    private static bool IsKeyed(InvocationExpressionSyntax call, RuleContext context) =>
        CallSyntax.ReceiverOf(call.Expression) is { } receiver && KeyUsers.IsMac(context.SymbolOf(receiver) as ITypeSymbol ?? context.TypeOf(receiver));
}

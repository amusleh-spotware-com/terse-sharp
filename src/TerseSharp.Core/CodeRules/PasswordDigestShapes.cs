using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class PasswordDigestShapes
{
    private const int FewestRounds = 100_000;

    private const string Derived = "System.Security.Cryptography.Rfc2898DeriveBytes";

    private const string Rounds = "use 600000 with SHA-256 and store the count beside the hash, so that old hashes still verify";

    private static readonly string[] Digests =
        ["System.Security.Cryptography.SHA256", "System.Security.Cryptography.SHA384", "System.Security.Cryptography.SHA512"];

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SecurityBasics, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression, SyntaxKind.InvocationExpression], Stretched),
        new(PolicyRule.SecurityBasics, [SyntaxKind.InvocationExpression], Digested),
    ];

    private static ImmutableArray<RuleHit> Stretched(SyntaxNode node, RuleContext context)
    {
        if (!PasswordText.Stretches(node))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(node) is IMethodSymbol target && IsDerivation(target.ContainingType) && RoundsOf(node, target, context) is > 1 and < FewestRounds and var rounds
            ? [new(string.Create(CultureInfo.InvariantCulture, $"PBKDF2 runs {rounds} iterations, below {FewestRounds}"), Rounds)]
            : [];
    }

    private static ImmutableArray<RuleHit> Digested(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [var data, ..] } call || CallSyntax.NameOf(call.Expression) is not ("HashData" or "ComputeHash"))
            return [];

        if (PasswordText.NameIn(data.Expression) is not { } password || PasswordText.IsStretched(call))
            return [];

        return context.Model is null || IsFastDigest(call, context)
            ? [new(password + " goes through one fast hash", "derive it with a random salt and 600000 iterations of " + Derivation(context)) { Advisory = true }]
            : [];
    }

    private static bool IsDerivation(INamedTypeSymbol owner) =>
        RuleGuards.IsNamed(owner, Derived) || RuleGuards.IsNamed(owner, "Microsoft.AspNetCore.Cryptography.KeyDerivation.KeyDerivation");

    private static int? RoundsOf(SyntaxNode node, IMethodSymbol target, RuleContext context) =>
        (CallArguments.Find(node, target, "iterations", "iterationCount"), target.MethodKind) switch
        {
            ({ } count, _) => context.ConstantOf(count).Value as int?,
            (null, MethodKind.Constructor) => 1000,
            _ => null,
        };

    private static bool IsFastDigest(InvocationExpressionSyntax call, RuleContext context) =>
        CallSyntax.ReceiverOf(call.Expression) is { } receiver
        && (context.SymbolOf(receiver) as ITypeSymbol ?? context.TypeOf(receiver)) is { } owner
        && Digests.Any(digest => RuleGuards.IsOrDerivesFrom(owner, digest));

    private static string Derivation(RuleContext context) =>
        context.Resolves(Derived, "Pbkdf2") ? "Rfc2898DeriveBytes.Pbkdf2" : "new Rfc2898DeriveBytes";
}

internal static class PasswordText
{
    public static bool Stretches(SyntaxNode node) =>
        node is InvocationExpressionSyntax call ? CallSyntax.NameOf(call.Expression) is "Pbkdf2" : CreatedTypes.NameOf(node) is "Rfc2898DeriveBytes";

    public static string? NameIn(ExpressionSyntax data) => Encoded(data) switch
    {
        (IdentifierNameSyntax or MemberAccessExpressionSyntax) and var name when SecretNames.IsPassword(CallSyntax.NameOf(name)) => RuleGuards.Shown(name),
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } joined => NameIn(joined.Left) ?? NameIn(joined.Right),
        _ => null,
    };

    public static bool IsStretched(InvocationExpressionSyntax call) =>
        call.Ancestors().Any(static outer => outer is ForStatementSyntax or WhileStatementSyntax or DoStatementSyntax)
        || ValueShapes.MemberOf(call).DescendantNodes().Any(static node => Stretches(node) || HashesSlowly(node));

    private static bool HashesSlowly(SyntaxNode node) =>
        node is InvocationExpressionSyntax { Expression: var callee } && CallSyntax.NameOf(callee) is "HashPassword" or "DeriveKey";

    private static ExpressionSyntax Encoded(ExpressionSyntax data) => OperandSyntax.Stripped(data) switch
    {
        InvocationExpressionSyntax { ArgumentList.Arguments: [var text] } call when CallSyntax.NameOf(call.Expression) is "GetBytes" => OperandSyntax.Stripped(text.Expression),
        IdentifierNameSyntax name when LocalOrigins.DeclaredOnce(name)?.Initializer?.Value is InvocationExpressionSyntax made => Encoded(made),
        var other => other,
    };
}

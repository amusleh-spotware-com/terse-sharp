using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ConstantKeyShapes
{
    private const string InitialVector = "IV";

    private static readonly FrozenDictionary<string, string> Roles = new Dictionary<string, string>
    {
        ["key"] = "key",
        ["rgbKey"] = "key",
        ["Key"] = "key",
        ["nonce"] = "nonce",
        ["iv"] = InitialVector,
        ["rgbIV"] = InitialVector,
        [InitialVector] = InitialVector,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SecurityBasics, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression, SyntaxKind.InvocationExpression], Handed),
        new(PolicyRule.SecurityBasics, [SyntaxKind.SimpleAssignmentExpression], Assigned),
    ];

    private static ImmutableArray<RuleHit> Handed(SyntaxNode node, RuleContext context)
    {
        if (!KeyUsers.TakesKey(node) || SignsSecret(node))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(node) is IMethodSymbol target
            ? [.. Roles.Where(role => IsConstant(CallArguments.Find(node, target, role.Key), target.ContainingType, context)).Select(role => Hit(target.ContainingType, role.Value))]
            : [];
    }

    private static ImmutableArray<RuleHit> Assigned(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax assignment || !SetsKey(assignment))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(assignment.Left) is IPropertySymbol role && IsConstant(assignment.Right, role.ContainingType, context)
            ? [Hit(role.ContainingType, Roles[role.Name])]
            : [];
    }

    private static bool SetsKey(AssignmentExpressionSyntax assignment) => CallSyntax.NameOf(assignment.Left) switch
    {
        "Key" => true,
        InitialVector => !OnlyDecrypts(assignment),
        _ => false,
    };

    private static bool SignsSecret(SyntaxNode node) =>
        node is InvocationExpressionSyntax { ArgumentList.Arguments: [_, var signed, ..] } call
        && CallSyntax.NameOf(call.Expression) is "HashData"
        && signed.DescendantNodes().OfType<IdentifierNameSyntax>().Any(NamesSecret);

    private static bool NamesSecret(IdentifierNameSyntax name) =>
        SecretNames.IsKeyBytes(name.Identifier.ValueText) || SecretNames.IsSecret(name.Identifier.ValueText);

    private static bool IsConstant(ExpressionSyntax? value, INamedTypeSymbol owner, RuleContext context) =>
        value is not null && KeyUsers.UsesKeys(owner) && IsFixed(value, owner, context);

    private static bool IsFixed(ExpressionSyntax value, INamedTypeSymbol owner, RuleContext context) =>
        ConstantBytes.AreFixed(value, context) || (ConstantBytes.AreZero(value) && !KeyUsers.IsMac(owner));

    private static bool OnlyDecrypts(AssignmentExpressionSyntax assignment)
    {
        var calls = ValueShapes.MemberOf(assignment).DescendantNodes().OfType<InvocationExpressionSyntax>().Select(static call => CallSyntax.NameOf(call.Expression)).ToArray();

        return calls.Any(static name => name.Contains("Decrypt", StringComparison.Ordinal)) && !calls.Any(static name => name.Contains("Encrypt", StringComparison.Ordinal));
    }

    private static RuleHit Hit(INamedTypeSymbol owner, string role) => new(owner.Name + " gets a constant " + role, role switch
    {
        "key" => "load the key at run time from configuration or a secret store",
        InitialVector => "call GenerateIV() for every message and store the IV beside the data",
        _ => "fill a new nonce for every message with RandomNumberGenerator.Fill and store it beside the data",
    });
}

internal static class KeyUsers
{
    private static readonly FrozenSet<string> Calls = FrozenSet.Create(StringComparer.Ordinal, "Encrypt", "CreateEncryptor", "EncryptCbc", "EncryptCfb", "HashData");

    private static readonly FrozenSet<string> Holders = FrozenSet.Create(
        StringComparer.Ordinal,
        "System.Security.Cryptography.AesGcm",
        "System.Security.Cryptography.AesCcm",
        "System.Security.Cryptography.ChaCha20Poly1305",
        "Microsoft.IdentityModel.Tokens.SymmetricSecurityKey");

    public static bool TakesKey(SyntaxNode node) =>
        node is InvocationExpressionSyntax call ? Calls.Contains(CallSyntax.NameOf(call.Expression)) : IsHolderName(CreatedTypes.NameOf(node));

    public static bool UsesKeys(INamedTypeSymbol owner) =>
        Holders.Contains(RuleGuards.FullName(owner)) || IsMac(owner) || RuleGuards.IsOrDerivesFrom(owner, "System.Security.Cryptography.SymmetricAlgorithm");

    public static bool IsMac(ITypeSymbol? owner) => RuleGuards.IsOrDerivesFrom(owner, "System.Security.Cryptography.HMAC");

    private static bool IsHolderName(string name) =>
        name.StartsWith("HMAC", StringComparison.Ordinal) || (name.Length > 0 && Holders.Any(holder => holder.EndsWith("." + name, StringComparison.Ordinal)));
}

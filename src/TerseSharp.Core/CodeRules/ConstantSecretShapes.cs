using System.Buffers;
using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ConstantSecretShapes
{
    private const string Store = "read it at run time from configuration, a secret store or an environment variable";

    private const int Shortest = 6;

    private static readonly ImmutableArray<string> PasswordWords = ["password", "passwd", "pwd"];

    private static readonly SearchValues<char> WhiteSpace = SearchValues.Create(" \t\r\n");

    private static readonly SearchValues<char> Chosen = SearchValues.Create("0123456789!@#%^&*?+=~");

    private static readonly FrozenSet<string> Accounts = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "", "db", "database", "admin", "smtp", "sql", "root", "user", "default", "connection", "certificate", "cert", "keystore",
        "postgres", "redis", "mail", "email", "ftp", "proxy", "master");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SecurityBasics, [SyntaxKind.StringLiteralExpression], Written) { Syntactic = true },
    ];

    private static ImmutableArray<RuleHit> Written(SyntaxNode node, RuleContext context) =>
        node is LiteralExpressionSyntax { Token.Value: string { Length: >= Shortest } text } literal ? [.. Connection(text), .. Password(literal, text)] : [];

    private static IEnumerable<RuleHit> Connection(string text)
    {
        if (ConnectionText.HoldsPassword(text))
            yield return new("a constant connection string holds a password", Store) { Advisory = true };

        if (ConnectionText.TrustsAnyServer(text))
            yield return new("a constant connection string sets TrustServerCertificate=True", "remove it and install a certificate the client can verify") { Advisory = true };
    }

    private static ImmutableArray<RuleHit> Password(LiteralExpressionSyntax literal, string text) =>
        TargetOf(literal) is { Length: > 0 } name && IsAccountPassword(name) && LooksChosen(text)
            ? [new(name + " is a constant", Store) { Advisory = true }]
            : [];

    private static string TargetOf(LiteralExpressionSyntax literal) => literal.Parent switch
    {
        EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax variable } => variable.Identifier.ValueText,
        EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax property } => property.Identifier.ValueText,
        AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression } assignment => CallSyntax.NameOf(assignment.Left),
        ArgumentSyntax { NameColon.Name.Identifier.ValueText: var parameter } => parameter,
        _ => "",
    };

    private static bool IsAccountPassword(string name)
    {
        var plain = name.Replace("_", "", StringComparison.Ordinal);

        return PasswordWords.Any(word => plain.EndsWith(word, StringComparison.OrdinalIgnoreCase) && Accounts.Contains(plain[..^word.Length]));
    }

    private static bool LooksChosen(string text) =>
        !ConnectionText.IsPlaceholder(text)
        && !text.AsSpan().ContainsAny(WhiteSpace)
        && text.AsSpan().ContainsAny(Chosen);
}

internal static class ConnectionText
{
    private static readonly FrozenSet<string> Servers = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "Server", "Data Source", "Host", "Address", "Addr");

    private static readonly FrozenSet<string> Passwords = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "Password", "Pwd");

    private static readonly FrozenSet<string> Trust = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "TrustServerCertificate", "Trust Server Certificate");

    private static readonly string[] Machine = ["localhost", "127.0.0.1", "(local", ".", "[::1]"];

    private static readonly string[] Placeholders = ["your", "xxx", "password", "changeme", "secret"];

    public static bool HoldsPassword(string text) =>
        ValueOf(text, Servers) is not null && ValueOf(text, Passwords) is { Length: > 0 } password && !IsPlaceholder(password);

    public static bool TrustsAnyServer(string text) =>
        ValueOf(text, Servers) is { } server
        && !Machine.Any(local => server.StartsWith(local, StringComparison.OrdinalIgnoreCase))
        && "true".Equals(ValueOf(text, Trust), StringComparison.OrdinalIgnoreCase);

    public static bool IsPlaceholder(string value) =>
        value is ['{' or '<' or '$' or '*' or '%' or '[' or '@' or '/', ..]
        || Placeholders.Any(word => value.Contains(word, StringComparison.OrdinalIgnoreCase));

    private static string? ValueOf(string text, FrozenSet<string> keys)
    {
        var names = keys.GetAlternateLookup<ReadOnlySpan<char>>();

        foreach (var range in text.AsSpan().Split(';'))
        {
            var pair = text.AsSpan(range);
            var at = pair.IndexOf('=');

            if (at > 0 && names.Contains(pair[..at].Trim()))
                return pair[(at + 1)..].Trim().ToString();
        }

        return null;
    }
}

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AotSuppressions
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.AotSafety, [SyntaxKind.CompilationUnit], Pragmas),
        new(PolicyRule.AotSafety, [SyntaxKind.Attribute], Attributes),
    ];

    private static ImmutableArray<RuleHit> Pragmas(SyntaxNode node, RuleContext context) => AotScope.Modes(context).Any && !AotScope.ChecksAFeature(node)
        ?
        [
            .. node
                .DescendantNodes(static child => child.ContainsDirectives, descendIntoTrivia: true)
                .OfType<PragmaWarningDirectiveTriviaSyntax>()
                .Where(static directive => directive.IsActive && directive.DisableOrRestoreKeyword.IsKind(SyntaxKind.DisableKeyword))
                .SelectMany(static directive => directive.ErrorCodes)
                .Where(static code => IsPublishCode(code.ToString()))
                .Select(static code => Hidden(code.ToString(), "a pragma") with { At = code }),
        ]
        : [];

    private static ImmutableArray<RuleHit> Attributes(SyntaxNode node, RuleContext context)
    {
        if (node is not AttributeSyntax { ArgumentList.Arguments: var arguments } attribute || !AotScope.Modes(context).Any)
            return [];

        var code = Code(arguments);

        return attribute.Name.GetLastToken().ValueText switch
        {
            "SuppressMessage" or "SuppressMessageAttribute" when IsPublishCode(code) && !AotScope.ChecksAFeature(node.SyntaxTree.GetRoot(context.Token)) => [Hidden(code, "[SuppressMessage]")],
            "UnconditionalSuppressMessage" or "UnconditionalSuppressMessageAttribute" when !IsJustified(arguments) =>
                [new("hides " + (code is "" ? "a publish warning" : code) + " with no Justification", "add Justification = \"...\" that says why the published app still works")],
            _ => [],
        };
    }

    private static RuleHit Hidden(string code, string tool) => new(
        "hides " + code + " with " + tool + ", and publishing reports it again",
        "fix " + code + ", or put [UnconditionalSuppressMessage] with a Justification on the one member");

    private static bool IsPublishCode(string code) => code is ['I' or 'i', 'L' or 'l', '2' or '3', _, _, _];

    private static string Code(SeparatedSyntaxList<AttributeArgumentSyntax> arguments) =>
        arguments is [_, { NameEquals: null, Expression: LiteralExpressionSyntax { Token.ValueText: var id } }, ..]
            ? WithoutTitle(id)
            : "";

    private static string WithoutTitle(string id) =>
        id.IndexOf(':', StringComparison.Ordinal) is >= 0 and var end ? id[..end] : id;

    private static bool IsJustified(SeparatedSyntaxList<AttributeArgumentSyntax> arguments) => arguments.Any(static argument =>
        argument.NameEquals is { Name.Identifier.ValueText: "Justification" }
        && argument.Expression is not LiteralExpressionSyntax { Token.ValueText: "" or " " or "null" or "<Pending>" });
}

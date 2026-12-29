using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SilencingDirectives
{
    public static ImmutableArray<RuleHit> Pragmas(SyntaxNode node, RuleContext context) =>
    [
        .. Active<PragmaWarningDirectiveTriviaSyntax>(node)
            .Where(static directive => Disables(directive.DisableOrRestoreKeyword))
            .Select(Pragma),
    ];

    public static ImmutableArray<RuleHit> NullableOff(SyntaxNode node, RuleContext context) => IsOffAlready(context) || FileOrigin.IsMigration(node, context)
        ? []
        :
        [
            .. Active<NullableDirectiveTriviaSyntax>(node)
                .Where(static directive => Disables(directive.SettingToken))
                .Select(static directive => new RuleHit(
                    "turns nullable checks off with " + ("#nullable disable " + directive.TargetToken.ValueText).TrimEnd(),
                    "delete the line and fix the warnings it hides") { At = directive }),
        ];

    private static IEnumerable<TDirective> Active<TDirective>(SyntaxNode node) where TDirective : DirectiveTriviaSyntax => FileOrigin.IsGenerated(node)
        ? []
        : node
            .DescendantNodes(static child => child.ContainsDirectives, descendIntoTrivia: true)
            .OfType<TDirective>()
            .Where(static directive => directive.IsActive);

    private static bool Disables(SyntaxToken setting) => setting.IsKind(SyntaxKind.DisableKeyword) && !setting.IsMissing;

    private static bool IsOffAlready(RuleContext context) =>
        context.Model?.Compilation.Options is CSharpCompilationOptions { NullableContextOptions: NullableContextOptions.Disable };

    private static RuleHit Pragma(PragmaWarningDirectiveTriviaSyntax directive)
    {
        ImmutableArray<string> codes = [.. directive.ErrorCodes.Select(Named)];
        var listed = string.Join(", ", codes);

        return new("disables " + (codes.IsEmpty ? "every warning" : listed) + " with a pragma", Remedy(codes, listed)) { At = directive };
    }

    private static string Remedy(ImmutableArray<string> codes, string listed) => codes switch
    {
        [] => "delete the line and fix what the build then reports",
        _ when codes.All(IsObsolete) => "call what the [Obsolete] message names, or mark the calling member [Obsolete] too, and delete the line",
        _ when codes.Any(IsCompiler) => "fix " + listed + " and delete the line",
        _ => "fix " + listed + " and delete the line, or put [SuppressMessage] with a Justification on the one member",
    };

    private static bool IsObsolete(string code) => code is "CS0612" or "CS0618" || code.StartsWith("SYSLIB0", StringComparison.OrdinalIgnoreCase);

    private static bool IsCompiler(string code) => code is "nullable" || IsObsolete(code) || code.StartsWith("CS", StringComparison.OrdinalIgnoreCase);

    private static string Named(ExpressionSyntax code) => code.IsKind(SyntaxKind.NumericLiteralExpression)
        ? "CS" + code.ToString().PadLeft(4, '0')
        : code.ToString();
}

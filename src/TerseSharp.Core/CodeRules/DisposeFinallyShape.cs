using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DisposeFinallyShape
{
    private const string Sync = "using";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ExceptionFlow, [SyntaxKind.TryStatement], Finally),
    ];

    private static ImmutableArray<RuleHit> Finally(SyntaxNode node, RuleContext context)
    {
        if (node is not TryStatementSyntax { Catches.Count: 0, Finally: { ContainsDirectives: false, Block.Statements: [var release] }, Parent: BlockSyntax block } guard)
            return [];

        if (Declared(guard, block) is not { Variables: [{ Initializer: not null } variable] } declaration || IsStillNeeded(guard, block, variable.Identifier.ValueText))
            return [];

        var name = variable.Identifier.ValueText;

        return Keyword(Written(release), name) is { } keyword && IsReleased(variable, keyword, context)
            ? [new("a try and finally only to dispose " + name, Using(keyword, declaration, block.Statements[^1] == guard && context.Compiles(LanguageFeature.UsingDeclaration)))]
            : [];
    }

    private static VariableDeclarationSyntax? Declared(TryStatementSyntax guard, BlockSyntax block) =>
        block.Statements.IndexOf(guard) is > 0 and var index && block.Statements[index - 1] is LocalDeclarationStatementSyntax { UsingKeyword.RawKind: 0 } local
            ? local.Declaration
            : null;

    private static bool IsStillNeeded(TryStatementSyntax guard, BlockSyntax block, string name) =>
        block.Statements.Any(later => later.SpanStart > guard.SpanStart && ExceptionSyntax.Mentions(later, name))
        || guard.Block.DescendantNodes().Any(node => IsRebound(node, name));

    private static bool IsRebound(SyntaxNode node, string name) => node switch
    {
        AssignmentExpressionSyntax { Left: IdentifierNameSyntax target } => string.Equals(target.Identifier.ValueText, name, StringComparison.Ordinal),
        ArgumentSyntax { RefKindKeyword.RawKind: not 0, Expression: IdentifierNameSyntax target } => string.Equals(target.Identifier.ValueText, name, StringComparison.Ordinal),
        _ => false,
    };

    private static string Written(StatementSyntax release) => string.Concat(release
        .DescendantTokens()
        .Where(static token => !token.IsKind(SyntaxKind.OpenBraceToken) && !token.IsKind(SyntaxKind.CloseBraceToken))
        .Select(static token => token.Text));

    private static string? Keyword(string release, string name)
    {
        var dispose = name + ".Dispose();";

        return release switch
        {
            _ when release == dispose || release == name + "?.Dispose();" => Sync,
            _ when release == "if(" + name + "!=null)" + dispose || release == "if(" + name + "isnotnull)" + dispose => Sync,
            _ when release == "await" + name + ".DisposeAsync();" => "await " + Sync,
            _ => null,
        };
    }

    private static bool IsReleased(VariableDeclaratorSyntax variable, string keyword, RuleContext context) => context.Model is null
        || (context.DeclaredBy(variable) is ILocalSymbol { Type: var type }
            && RuleGuards.IsOrDerivesFrom(type, keyword is Sync ? "System.IDisposable" : "System.IAsyncDisposable"));

    private static string Using(string keyword, VariableDeclarationSyntax declaration, bool isLast) => isLast
        ? keyword + " " + RuleGuards.Shown(declaration) + ";"
        : keyword + " (" + RuleGuards.Shown(declaration) + ") { ... }";
}

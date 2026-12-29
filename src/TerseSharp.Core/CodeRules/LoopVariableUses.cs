using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LoopVariableUses
{
    public static IEnumerable<IdentifierNameSyntax> Within(ForEachStatementSyntax loop) => loop.Statement
        .DescendantNodes()
        .OfType<IdentifierNameSyntax>()
        .Where(name => string.Equals(name.Identifier.ValueText, loop.Identifier.ValueText, StringComparison.Ordinal));

    public static bool AllowRefStruct(ForEachStatementSyntax loop, RuleContext context) =>
        !Suspends(loop.Statement)
        && !Within(loop).Any(use => SpanUses.IsCaptured(use, loop))
        && MemberAllows(loop, context);

    private static bool MemberAllows(ForEachStatementSyntax loop, RuleContext context) =>
        !Suspends(ValueShapes.MemberOf(loop)) || context.Compiles(LanguageFeature.ParamsSpan);

    private static bool Suspends(SyntaxNode scope) =>
        scope.DescendantTokens().Any(static token => token.IsKind(SyntaxKind.AwaitKeyword) || token.IsKind(SyntaxKind.YieldKeyword));
}

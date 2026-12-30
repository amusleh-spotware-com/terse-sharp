using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal static class FieldPragmas
{
    public static bool Hides(SyntaxNode root) => root is CSharpSyntaxNode node && node.GetFirstDirective(IsHiding) is not null;

    private static bool IsHiding(DirectiveTriviaSyntax directive) =>
        directive is PragmaWarningDirectiveTriviaSyntax { ErrorCodes: var codes } && (codes.Count is 0 || codes.Any(IsFieldWarning));

    private static bool IsFieldWarning(ExpressionSyntax code) =>
        FieldUses.Warnings.Contains(code.ToString()) || (int.TryParse(code.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && FieldUses.Warnings.Contains(string.Create(CultureInfo.InvariantCulture, $"CS{number:0000}")));
}

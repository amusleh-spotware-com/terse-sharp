using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal static class NullableContext
{
    public static bool Same(CompilationUnitSyntax before, CompilationUnitSyntax after)
    {
        if (before.Members.Count is 0 || after.Members.Count is 0)
            return true;

        var left = before.GetFirstDirective(IsNullable);
        var right = after.GetFirstDirective(IsNullable);

        while (left is not null && right is not null && SyntaxFactory.AreEquivalent(left, right))
        {
            left = left.GetNextDirective(IsNullable);
            right = right.GetNextDirective(IsNullable);
        }

        return left is null && right is null;
    }

    private static bool IsNullable(DirectiveTriviaSyntax directive) => directive.IsKind(SyntaxKind.NullableDirectiveTrivia);
}

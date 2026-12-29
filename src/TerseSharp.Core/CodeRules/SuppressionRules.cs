using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core.CodeRules;

internal static class SuppressionRules
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Suppressions, [SyntaxKind.CompilationUnit], SilencingDirectives.Pragmas) { Syntactic = true },
        new(PolicyRule.Suppressions, [SyntaxKind.CompilationUnit], SilencingDirectives.NullableOff),
        new(PolicyRule.Suppressions, [SyntaxKind.Attribute], UnjustifiedSuppression.Judge),
        new(PolicyRule.NullForgiving, [SyntaxKind.SuppressNullableWarningExpression], NullForgivingShape.Judge),
    ];
}

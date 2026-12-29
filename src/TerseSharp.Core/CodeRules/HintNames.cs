using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class HintNames
{
    public static ImmutableArray<RuleHit> Judge(InvocationExpressionSyntax call, ExpressionSyntax hint, RuleContext context)
    {
        if (context.ConstantOf(hint).HasValue)
        {
            return RunsPerItem(call, context)
                ? [new("adds " + RuleGuards.Shown(hint) + " once per item, and the second one throws", "put the item in the name: its namespace, a dot, its name and \".g.cs\"")]
                : [];
        }

        return TypeName(hint, context) is { } name
            ? [new("names the file by " + RuleGuards.Shown(name) + " alone, so two types with one name in two namespaces collide", "put the namespace of the type in front of " + RuleGuards.Shown(name))]
            : [];
    }

    private static bool RunsPerItem(InvocationExpressionSyntax call, RuleContext context) => call.FirstAncestorOrSelf<TypeDeclarationSyntax>()?
        .DescendantNodes()
        .OfType<InvocationExpressionSyntax>()
        .Where(GeneratorApi.IsOutput)
        .Any(output => output.ArgumentList.Arguments is [{ Expression: var source }, { Expression: var action }]
            && Runs(action, call)
            && GeneratorApi.RunsPerItem(context.TypeOf(source))) is true;

    private static bool Runs(ExpressionSyntax action, InvocationExpressionSyntax call) =>
        action.Span.Contains(call.Span)
        || (call.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { Identifier.ValueText: var method }
            && action.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(name => string.Equals(name.Identifier.ValueText, method, StringComparison.Ordinal)));

    private static ExpressionSyntax? TypeName(ExpressionSyntax hint, RuleContext context) =>
        Parts(hint).Where(part => !context.ConstantOf(part).HasValue).ToArray() is [var only] && IsTypeName(only, context) ? only : null;

    private static IEnumerable<ExpressionSyntax> Parts(ExpressionSyntax hint) => hint switch
    {
        BinaryExpressionSyntax sum when sum.IsKind(SyntaxKind.AddExpression) => Parts(sum.Left).Concat(Parts(sum.Right)),
        InterpolatedStringExpressionSyntax text => text.Contents.OfType<InterpolationSyntax>().Select(static hole => hole.Expression),
        ParenthesizedExpressionSyntax inner => Parts(inner.Expression),
        _ => [hint],
    };

    private static bool IsTypeName(ExpressionSyntax part, RuleContext context) => part switch
    {
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Name" or "MetadataName", Expression: var type } => RuleGuards.IsOrDerivesFrom(context.TypeOf(type), "Microsoft.CodeAnalysis.ITypeSymbol"),
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Text" or "ValueText", Expression: var token } => IsTypeName(token, context),
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Identifier", Expression: var declaration } => RuleGuards.IsOrDerivesFrom(context.TypeOf(declaration), "Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax"),
        _ => false,
    };
}

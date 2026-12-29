using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class MarkupSources
{
    public static bool AreSafe(ExpressionSyntax value, RuleContext context, int hops) =>
        LocalOf(value) is { } name && context.SymbolOf(name) is ILocalSymbol local && HasSafeSources(SourcesOf(name, local), context, hops);

    private static bool HasSafeSources(ExpressionSyntax[] sources, RuleContext context, int hops) =>
        sources.Length > 0 && sources.All(source => SafeMarkup.IsSafePart(source, context, hops));

    private static IdentifierNameSyntax? LocalOf(ExpressionSyntax value) => value switch
    {
        IdentifierNameSyntax name => name,
        InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0, Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ToString", Expression: IdentifierNameSyntax name } } => name,
        _ => null,
    };

    private static ExpressionSyntax[] SourcesOf(IdentifierNameSyntax name, ILocalSymbol local)
    {
        var nodes = ValueShapes.MemberOf(name).DescendantNodes();
        var assigned = nodes.SelectMany(node => AssignedBy(node, name.Identifier.ValueText));

        return local.Type.SpecialType is SpecialType.System_String
            ? [.. assigned]
            : [.. assigned, .. nodes.SelectMany(node => AddedBy(node, name.Identifier.ValueText))];
    }

    private static IEnumerable<ExpressionSyntax> AssignedBy(SyntaxNode node, string name) => node switch
    {
        VariableDeclaratorSyntax { Initializer.Value: { } value } declared when declared.Identifier.ValueText == name => GivenBy(value),
        AssignmentExpressionSyntax { Left: IdentifierNameSyntax target } assigned when target.Identifier.ValueText == name => GivenBy(assigned.Right),
        ArgumentSyntax { Expression: IdentifierNameSyntax passed } argument when passed.Identifier.ValueText == name && !argument.RefKindKeyword.IsKind(SyntaxKind.None) => [passed],
        _ => [],
    };

    private static IEnumerable<ExpressionSyntax> AddedBy(SyntaxNode node, string name) => node switch
    {
        InvocationExpressionSyntax call when RootOf(call) == name => ValuesOf(call.ArgumentList),
        ArgumentSyntax { Expression: IdentifierNameSyntax passed } when passed.Identifier.ValueText == name => [passed],
        _ => [],
    };

    private static IEnumerable<ExpressionSyntax> GivenBy(ExpressionSyntax value) =>
        value is BaseObjectCreationExpressionSyntax created ? ValuesOf(created.ArgumentList) : [value];

    private static IEnumerable<ExpressionSyntax> ValuesOf(ArgumentListSyntax? arguments) =>
        arguments?.Arguments.Select(static argument => argument.Expression) ?? [];

    private static string? RootOf(ExpressionSyntax chain) => chain switch
    {
        InvocationExpressionSyntax call => RootOf(call.Expression),
        MemberAccessExpressionSyntax access => RootOf(access.Expression),
        IdentifierNameSyntax name => name.Identifier.ValueText,
        _ => null,
    };
}

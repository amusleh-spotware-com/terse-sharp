using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CallArguments
{
    public static ExpressionSyntax? Find(SyntaxNode call, IMethodSymbol target, params ReadOnlySpan<string> names)
    {
        foreach (var (index, argument) in ListOf(call).Index())
        {
            if (names.Contains(SlotOf(argument, index, target)))
                return OperandSyntax.Stripped(argument.Expression);
        }

        return null;
    }

    public static IReadOnlyList<ArgumentSyntax> ListOf(SyntaxNode call) => call switch
    {
        InvocationExpressionSyntax invocation => invocation.ArgumentList.Arguments,
        BaseObjectCreationExpressionSyntax { ArgumentList: { } list } => list.Arguments,
        _ => [],
    };

    public static ExpressionSyntax? Initial(BaseObjectCreationExpressionSyntax creation, string member) => creation.Initializer?.Expressions
        .OfType<AssignmentExpressionSyntax>()
        .FirstOrDefault(assignment => CallSyntax.NameOf(assignment.Left).Equals(member, StringComparison.Ordinal))?.Right;

    public static ImmutableArray<ExpressionSyntax> Listed(ExpressionSyntax? list) => list switch
    {
        CollectionExpressionSyntax items when items.Elements.All(static item => item is ExpressionElementSyntax) => [.. items.Elements.OfType<ExpressionElementSyntax>().Select(static item => item.Expression)],
        InitializerExpressionSyntax items => [.. items.Expressions],
        ArrayCreationExpressionSyntax { Initializer: { } items } => [.. items.Expressions],
        ImplicitArrayCreationExpressionSyntax { Initializer: var items } => [.. items.Expressions],
        _ => [],
    };

    private static string SlotOf(ArgumentSyntax argument, int index, IMethodSymbol target) =>
        argument.NameColon?.Name.Identifier.ValueText
        ?? (index < target.Parameters.Length ? target.Parameters[index].Name : "");
}

internal static class CreatedTypes
{
    public static string NameOf(SyntaxNode creation) => creation switch
    {
        ObjectCreationExpressionSyntax created => LastName(created.Type),
        ImplicitObjectCreationExpressionSyntax { Parent: EqualsValueClauseSyntax { Parent: { } target } } => DeclaredName(target),
        _ => "",
    };

    private static string DeclaredName(SyntaxNode target) => target switch
    {
        VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax declaration } => LastName(declaration.Type),
        PropertyDeclarationSyntax property => LastName(property.Type),
        _ => "",
    };

    private static string LastName(TypeSyntax type) => type switch
    {
        QualifiedNameSyntax qualified => LastName(qualified.Right),
        AliasQualifiedNameSyntax qualified => LastName(qualified.Name),
        NullableTypeSyntax optional => LastName(optional.ElementType),
        SimpleNameSyntax name => name.Identifier.ValueText,
        _ => "",
    };
}

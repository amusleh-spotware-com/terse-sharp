using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal enum TokenNearness
{
    Linked,
    Token,
    Source,
    Carrier,
    Member,
    MemberSource,
}

internal sealed record ReachableToken(string Expression, TokenNearness Nearness, int Position);

internal static class TokenHolder
{
    public static ReachableToken? Read(ISymbol symbol) => symbol switch
    {
        ILocalSymbol local => Held(local, TypeOf(local), TokenNearness.Token, LinkedArguments(local).Count > 0 ? TokenNearness.Linked : TokenNearness.Source),
        IParameterSymbol parameter => Held(parameter, parameter.Type, TokenNearness.Token, TokenNearness.Source) ?? Carried(parameter),
        IFieldSymbol field when !IsNone(field) => Held(field, field.Type, TokenNearness.Member, TokenNearness.MemberSource) ?? Requested(field, field.Type),
        IPropertySymbol property => Held(property, property.Type, TokenNearness.Member, TokenNearness.MemberSource) ?? Requested(property, property.Type),
        _ => null,
    };

    public static SeparatedSyntaxList<ArgumentSyntax> LinkedArguments(ILocalSymbol local) =>
        DeclaratorOf(local) is { Initializer.Value: InvocationExpressionSyntax call } && CallSyntax.NameOf(call.Expression) is "CreateLinkedTokenSource"
            ? call.ArgumentList.Arguments
            : default;

    private static VariableDeclaratorSyntax? DeclaratorOf(ILocalSymbol local) =>
        local.DeclaringSyntaxReferences is [var reference, ..] ? reference.GetSyntax() as VariableDeclaratorSyntax : null;

    private static ITypeSymbol TypeOf(ILocalSymbol local) => DeclaratorOf(local) is { Parent: VariableDeclarationSyntax { Type: NullableTypeSyntax } }
        ? local.Type
        : local.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);

    private static ReachableToken? Held(ISymbol symbol, ITypeSymbol type, TokenNearness token, TokenNearness source)
    {
        if (TaskTypes.IsToken(type))
            return new(symbol.Name, token, PositionOf(symbol));

        return TaskTypes.IsSource(type) && TokenScope.IsKnownToBeSet(symbol, type)
            ? new(symbol.Name + ".Token", source, PositionOf(symbol))
            : null;
    }

    private static ReachableToken? Carried(IParameterSymbol parameter) =>
        parameter.Type.NullableAnnotation is not NullableAnnotation.Annotated
            && !RuleGuards.IsOrDerivesFrom(parameter.Type, "System.Exception")
            && TokensOf(parameter.Type) is [var only]
                ? new(parameter.Name + "." + only.Name, TokenNearness.Carrier, PositionOf(parameter))
                : null;

    private static IPropertySymbol[] TokensOf(ITypeSymbol type) =>
    [
        .. MethodTwins.Hierarchy(type)
            .SelectMany(static level => level.GetMembers())
            .OfType<IPropertySymbol>()
            .Where(static property => property is { IsStatic: false, DeclaredAccessibility: Accessibility.Public } && TaskTypes.IsToken(property.Type)),
    ];

    private static ReachableToken? Requested(ISymbol symbol, ITypeSymbol type) =>
        RuleGuards.IsOrDerivesFrom(type, "Microsoft.AspNetCore.Http.HttpContext")
            ? new(symbol.Name + ".RequestAborted", TokenNearness.Member, PositionOf(symbol))
            : null;

    private static int PositionOf(ISymbol symbol) => symbol.Locations is [var location, ..] ? location.SourceSpan.Start : 0;

    private static bool IsNone(IFieldSymbol field) => field.DeclaringSyntaxReferences is [var reference, ..]
        && reference.GetSyntax() is VariableDeclaratorSyntax
        {
            Initializer.Value: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "None" } or LiteralExpressionSyntax { Token.ValueText: "default" },
        };
}

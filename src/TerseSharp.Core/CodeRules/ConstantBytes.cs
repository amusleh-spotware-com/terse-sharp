using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ConstantBytes
{
    private const int Deepest = 4;

    public static bool AreFixed(ExpressionSyntax value, RuleContext context) => AreFixed(value, context, 0);

    public static bool AreZero(ExpressionSyntax value) =>
        OperandSyntax.Stripped(value) is ArrayCreationExpressionSyntax { Initializer: null, Type.RankSpecifiers: [{ Sizes: [LiteralExpressionSyntax { Token.Value: > 0 }] }] };

    private static bool AreFixed(ExpressionSyntax value, RuleContext context, int depth) => depth < Deepest && OperandSyntax.Stripped(value) switch
    {
        LiteralExpressionSyntax literal => literal.IsKind(SyntaxKind.Utf8StringLiteralExpression),
        InvocationExpressionSyntax call => AreDecoded(call, context, depth),
        (NameSyntax or MemberAccessExpressionSyntax) and var name => AreKept(name, context, depth),
        var list => AreListed(list, context),
    };

    private static bool AreKept(ExpressionSyntax name, RuleContext context, int depth) =>
        Origin(name, context) is { } origin && AreFixed(origin, context, depth + 1);

    private static bool AreListed(ExpressionSyntax list, RuleContext context) =>
        CallArguments.Listed(list) is { IsEmpty: false } items && items.All(item => context.ConstantOf(item).HasValue);

    private static bool AreDecoded(InvocationExpressionSyntax call, RuleContext context, int depth) => (CallSyntax.NameOf(call.Expression), call.ArgumentList.Arguments) switch
    {
        ("ToArray", []) => CallSyntax.ReceiverOf(call.Expression) is { } receiver && AreFixed(receiver, context, depth + 1),
        ("GetBytes" or "FromBase64String" or "FromHexString", [var text]) => context.ConstantOf(text.Expression).Value is string && Decodes(context.SymbolOf(call)?.ContainingType),
        _ => false,
    };

    private static bool Decodes(INamedTypeSymbol? owner) =>
        RuleGuards.IsNamed(owner, "System.Convert") || RuleGuards.IsOrDerivesFrom(owner, "System.Text.Encoding");

    private static ExpressionSyntax? Origin(ExpressionSyntax name, RuleContext context) => context.SymbolOf(name) switch
    {
        ILocalSymbol when name is IdentifierNameSyntax local => LocalOrigins.DeclaredOnce(local)?.Initializer?.Value,
        IFieldSymbol { IsReadOnly: true, IsStatic: true } field => InitialOf(field, name, context),
        IPropertySymbol { SetMethod: null, IsStatic: true } property => InitialOf(property, name, context),
        _ => null,
    };

    private static ExpressionSyntax? InitialOf(ISymbol member, ExpressionSyntax name, RuleContext context) =>
        member.DeclaringSyntaxReferences is [var declared] && declared.SyntaxTree == name.SyntaxTree
            ? declared.GetSyntax(context.Token) switch
            {
                VariableDeclaratorSyntax field => field.Initializer?.Value,
                PropertyDeclarationSyntax property => property.ExpressionBody?.Expression ?? property.Initializer?.Value,
                _ => null,
            }
            : null;
}

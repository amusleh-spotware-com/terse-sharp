using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiSyntax
{
    public static ExpressionSyntax RootOf(ExpressionSyntax target) => CallSyntax.ReceiverOf(target) is { } outer ? RootOf(outer) : target;

    public static bool Names(SyntaxNode node, Func<string, bool> wanted) =>
        node.DescendantNodes().OfType<SimpleNameSyntax>().Any(name => wanted(name.Identifier.ValueText));

    public static bool ReturnsToUi(SyntaxNode function) => Names(function, static name =>
        name is "CheckAccess" or "VerifyAccess" or "InvokeRequired" || name.StartsWith("SwitchTo", StringComparison.Ordinal));

    public static bool IsShared(ExpressionSyntax target, SyntaxNode function, RuleContext context) =>
        RootOf(target) is var root and (IdentifierNameSyntax or ThisExpressionSyntax or BaseExpressionSyntax)
        && !IsDeclaredIn(ValueOf(context.SymbolOf(root), function), function);

    public static VariableDeclaratorSyntax? CreatedLocal(IdentifierNameSyntax name) =>
        LocalOrigins.DeclaredOnce(name) is { Initializer.Value: BaseObjectCreationExpressionSyntax } created ? created : null;

    private static ISymbol? ValueOf(ISymbol? symbol, SyntaxNode function) => symbol switch
    {
        ILocalSymbol => symbol,
        IParameterSymbol when function is AnonymousFunctionExpressionSyntax => symbol,
        _ => null,
    };

    private static bool IsDeclaredIn(ISymbol? value, SyntaxNode function) =>
        value is not null && value.DeclaringSyntaxReferences.Any(part => function.Span.Contains(part.Span));
}

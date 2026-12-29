using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CollectionCalls
{
    public static bool MayChange(SimpleNameSyntax name, RuleContext context) =>
        context.SymbolOf(name) is IMethodSymbol method && !OnlyReads(method) && IsCollection(ReceiverOf(name), context);

    public static bool IsOnNewLocal(SimpleNameSyntax name, RuleContext context) =>
        ReceiverOf(name) is { } receiver
        && context.SymbolOf(receiver) is ILocalSymbol { DeclaringSyntaxReferences: [var declared] }
        && declared.GetSyntax(context.Token) is VariableDeclaratorSyntax { Initializer.Value: BaseObjectCreationExpressionSyntax or CollectionExpressionSyntax };

    private static bool OnlyReads(IMethodSymbol method) => LinqCalls.IsLinq(method) || method.Name is nameof(Enumerable.ToArray) || method.Name.StartsWith("Contains", StringComparison.Ordinal);

    private static ExpressionSyntax? ReceiverOf(SimpleNameSyntax name) =>
        name.Parent is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax ? CallSyntax.ReceiverOf((ExpressionSyntax)name.Parent) : null;

    private static bool IsCollection(ExpressionSyntax? receiver, RuleContext context) =>
        receiver is not null
        && context.TypeOf(receiver) is { SpecialType: not SpecialType.System_String } type
        && RuleGuards.IsOrDerivesFrom(type, "System.Collections.IEnumerable");
}

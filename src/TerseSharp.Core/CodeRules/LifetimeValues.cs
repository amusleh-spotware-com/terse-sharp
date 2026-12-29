using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LifetimeValues
{
    public static ExpressionSyntax Outer(ExpressionSyntax inner) => inner.Parent switch
    {
        MemberAccessExpressionSyntax access when access.Expression == inner => Outer(access),
        InvocationExpressionSyntax call when call.Expression == inner => Outer(call),
        ElementAccessExpressionSyntax item when item.Expression == inner => Outer(item),
        ConditionalAccessExpressionSyntax chain when chain.Expression == inner => Outer(chain),
        AwaitExpressionSyntax awaited => Outer(awaited),
        ParenthesizedExpressionSyntax wrapped => Outer(wrapped),
        _ => inner,
    };

    public static bool IsLeaving(ExpressionSyntax outer) => outer.Parent switch
    {
        ReturnStatementSyntax or YieldStatementSyntax or ArrowExpressionClauseSyntax or AnonymousFunctionExpressionSyntax => true,
        AssignmentExpressionSyntax assigned => assigned.Right == outer,
        _ => false,
    };

    public static bool LeavesWith(ExpressionSyntax whole, RuleContext context)
    {
        var outer = Outer(whole);

        if (context.Model is null || IsPlain(context.TypeOf(outer)))
            return false;

        return IsLeaving(outer) || (LifetimeLocal.Holding(outer) is { } next && next.References.Any(reference => IsReturned(reference, context)));
    }

    private static bool IsReturned(SyntaxNode reference, RuleContext context) =>
        reference.FirstAncestorOrSelf<ReturnStatementSyntax>()?.Expression is { } value && !IsPlain(context.TypeOf(value));

    public static bool IsPlain(ITypeSymbol? type) => type switch
    {
        IArrayTypeSymbol array => IsPlain(array.ElementType),
        { SpecialType: not SpecialType.None and not SpecialType.System_Object } => true,
        { TypeKind: TypeKind.Enum } => true,
        _ => false,
    };

    public static bool ReturnsItself(ITypeSymbol? type, IMethodSymbol method) => method.IsExtensionMethod || IsSelf(type, method.ReturnType);

    public static bool IsSelf(ITypeSymbol? type, ITypeSymbol result)
    {
        for (var current = type; current is { SpecialType: not SpecialType.System_Object }; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, result))
                return true;
        }

        return type?.AllInterfaces.Contains(result, SymbolEqualityComparer.Default) is true;
    }

    public static bool HandsOutTask(SyntaxNode block, RuleContext context) => context.Model is not null && block
        .DescendantNodes()
        .OfType<ReturnStatementSyntax>()
        .Any(returned => returned.Expression is { } value && IsTask(context.TypeOf(value)));

    private static bool IsTask(ITypeSymbol? type) =>
        type is INamedTypeSymbol named
        && RuleGuards.FullName(named) is "System.Threading.Tasks.Task" or "System.Threading.Tasks.Task`1" or "System.Threading.Tasks.ValueTask" or "System.Threading.Tasks.ValueTask`1";
}

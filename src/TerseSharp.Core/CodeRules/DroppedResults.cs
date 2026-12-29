using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DroppedResults
{
    private const string ImmutablePrefix = "System.Collections.Immutable.Immutable";
    private const string ContractPrefix = "System.Collections.Immutable.IImmutable";

    private static readonly FrozenSet<string> Values = FrozenSet.Create(
        StringComparer.Ordinal,
        "System.String",
        "System.DateTime",
        "System.DateTimeOffset",
        "System.DateOnly",
        "System.TimeOnly",
        "System.TimeSpan");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.IgnoredOrWrongValue, [SyntaxKind.ExpressionStatement], Dropped),
    ];

    private static ImmutableArray<RuleHit> Dropped(SyntaxNode node, RuleContext context)
    {
        if (node is not ExpressionStatementSyntax statement || Called(statement.Expression) is not { } call || IsThrowProbe(statement))
            return [];

        if (context.Model is not null && !OnlyReturns(context.SymbolOf(call)))
            return [];

        return [new("ignores the result of " + RuleGuards.Shown(statement.Expression), Fix(call, context))];
    }

    private static InvocationExpressionSyntax? Called(ExpressionSyntax expression) => expression switch
    {
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax } call => call,
        ConditionalAccessExpressionSyntax { WhenNotNull: InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax } call } => call,
        _ => null,
    };

    private static bool IsThrowProbe(ExpressionStatementSyntax statement) =>
        statement.Parent is BlockSyntax { Statements.Count: 1, Parent: AnonymousFunctionExpressionSyntax or TryStatementSyntax };

    private static bool OnlyReturns(ISymbol? symbol) =>
        symbol is IMethodSymbol { IsStatic: false, ReturnsVoid: false, MethodKind: MethodKind.Ordinary, Name: not nameof(ToString) } method
        && IsValue(RuleGuards.FullName(method.ContainingType))
        && method.Parameters.All(IsInput);

    private static bool IsValue(string type) => Values.Contains(type) || IsImmutable(type);

    private static bool IsImmutable(string type) =>
        !type.Contains('+', StringComparison.Ordinal)
        && (type.StartsWith(ImmutablePrefix, StringComparison.Ordinal) || type.StartsWith(ContractPrefix, StringComparison.Ordinal));

    private static bool IsInput(IParameterSymbol parameter) =>
        parameter is { RefKind: RefKind.None, Type.TypeKind: not TypeKind.Delegate } && !RuleGuards.IsNamed(parameter.Type, "System.Span`1");

    private static string Fix(InvocationExpressionSyntax call, RuleContext context) =>
        call.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax target }
        && IsAssignable(context.SymbolOf(target))
        && SymbolEqualityComparer.Default.Equals(context.TypeOf(target), context.TypeOf(call))
            ? RuleGuards.Shown(target) + " = " + RuleGuards.Shown(call)
            : "use the value it returns, or delete the call";

    private static bool IsAssignable(ISymbol? symbol) => symbol
        is ILocalSymbol { IsForEach: false, IsUsing: false, IsConst: false }
        or IParameterSymbol
        or IFieldSymbol { IsReadOnly: false, IsConst: false };
}

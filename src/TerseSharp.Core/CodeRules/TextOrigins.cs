using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TextOrigins
{
    private static readonly FrozenSet<string> Keeping =
        FrozenSet.Create(StringComparer.Ordinal, "Trim", "TrimStart", "TrimEnd", "ToLower", "ToUpper", "ToLowerInvariant", "ToUpperInvariant", "ToString");

    private static readonly FrozenSet<string> Walks =
        FrozenSet.Create(StringComparer.Ordinal, "Select", "SelectMany", "Where", "ConvertAll", "Aggregate");

    public static bool IsOutside(ExpressionSyntax value, RuleContext context) =>
        ArrivesAsText(value, context) && !TextChecks.Covers(value);

    private static bool ArrivesAsText(ExpressionSyntax value, RuleContext context) =>
        IsText(context.TypeOf(value)) && Arrives(value, context);

    private static bool IsText(ITypeSymbol? type) => type switch
    {
        { SpecialType: SpecialType.System_String or SpecialType.System_Object } => true,
        IArrayTypeSymbol list => IsText(list.ElementType),
        INamedTypeSymbol { TypeArguments: [var item] } => IsText(item),
        _ => RuleGuards.IsNamed(type, "Microsoft.Extensions.Primitives.StringValues"),
    };

    private static bool Arrives(ExpressionSyntax value, RuleContext context) => OperandSyntax.Stripped(value) switch
    {
        ElementAccessExpressionSyntax element => Arrives(element.Expression, context),
        ConditionalAccessExpressionSyntax access => Arrives(access.WhenNotNull, context),
        PostfixUnaryExpressionSyntax asserted => Arrives(asserted.Operand, context),
        InvocationExpressionSyntax call => IsKept(call.Expression, context),
        var name => IsFromCaller(context.SymbolOf(name), context),
    };

    private static bool IsKept(ExpressionSyntax callee, RuleContext context) =>
        Keeping.Contains(CallSyntax.NameOf(callee)) && CallSyntax.ReceiverOf(callee) is { } receiver && ArrivesAsText(receiver, context);

    private static bool IsFromCaller(ISymbol? symbol, RuleContext context) => symbol switch
    {
        IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.Constructor } } => false,
        IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.AnonymousFunction } } item => IsCallerItem(item, context),
        IParameterSymbol => true,
        IPropertySymbol { IsStatic: false, SetMethod: not null } => true,
        ILocalSymbol local => LoopSource(local, context) is { } source && Arrives(source, context),
        _ => false,
    };

    private static bool IsCallerItem(IParameterSymbol item, RuleContext context)
    {
        var lambda = item.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(context.Token).FirstAncestorOrSelf<LambdaExpressionSyntax>();

        if (lambda?.Parent?.Parent?.Parent is not InvocationExpressionSyntax call || !Walks.Contains(CallSyntax.NameOf(call.Expression)))
            return true;

        return CallSyntax.ReceiverOf(call.Expression) is { } source && Arrives(source, context);
    }

    private static ExpressionSyntax? LoopSource(ILocalSymbol local, RuleContext context) =>
        (local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(context.Token) as ForEachStatementSyntax)?.Expression;
}

internal static class TextChecks
{
    private const string Pattern = "IsMatch";

    private static readonly FrozenSet<string> Lookups = FrozenSet.Create(StringComparer.Ordinal, "Contains", "ContainsKey", "IsDefined", Pattern);

    private static readonly string[] Prefixes =
        ["Validate", "Verify", "Ensure", "Check", "Assert", "IsValid", "IsSafe", "IsAllowed", "IsKnown", "TryParse"];

    public static bool Covers(ExpressionSyntax value)
    {
        var bare = OperandSyntax.Stripped(value);

        return ValueShapes.MemberOf(value).DescendantNodes().Any(node => IsCheckOf(node, bare));
    }

    public static bool IsCheckName(string name) =>
        Lookups.Contains(name) || Prefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));

    private static bool IsCheckOf(SyntaxNode node, ExpressionSyntax value) => node switch
    {
        InvocationExpressionSyntax call => IsCheckName(CallSyntax.NameOf(call.Expression)) && Judged(call).Any(argument => OperandSyntax.AreSame(argument.Expression, value)),
        IsPatternExpressionSyntax test => OperandSyntax.AreSame(test.Expression, value) && test.Pattern.DescendantNodes().Any(IsWord),
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.EqualsExpression or (int)SyntaxKind.NotEqualsExpression } test => OperandSyntax.AreSame(test.Left, value) && IsWord(test.Right),
        _ => false,
    };

    private static IEnumerable<ArgumentSyntax> Judged(InvocationExpressionSyntax call) =>
        CallSyntax.NameOf(call.Expression) is Pattern ? call.ArgumentList.Arguments.Take(1) : call.ArgumentList.Arguments;

    private static bool IsWord(SyntaxNode node) => node is LiteralExpressionSyntax { Token.Value: string { Length: > 0 } };
}

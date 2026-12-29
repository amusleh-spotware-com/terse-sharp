using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TextOrigins
{
    private static readonly FrozenSet<string> Keeping =
        FrozenSet.Create(StringComparer.Ordinal, "Trim", "TrimStart", "TrimEnd", "ToLower", "ToUpper", "ToLowerInvariant", "ToUpperInvariant", "ToString");

    public static bool IsOutside(ExpressionSyntax value, RuleContext context) => IsOutside(value, context, 0);

    public static bool IsOutside(ExpressionSyntax value, RuleContext context, int hops) =>
        ArrivesAsText(value, context, hops) && !TextChecks.Covers(value);

    private static bool ArrivesAsText(ExpressionSyntax value, RuleContext context, int hops) =>
        IsText(context.TypeOf(value)) && Arrives(value, context, hops);

    private static bool IsText(ITypeSymbol? type) => type switch
    {
        { SpecialType: SpecialType.System_String or SpecialType.System_Object } => true,
        IArrayTypeSymbol list => IsText(list.ElementType),
        INamedTypeSymbol { TypeArguments: [var item] } => IsText(item),
        _ => RuleGuards.IsNamed(type, "Microsoft.Extensions.Primitives.StringValues"),
    };

    private static bool Arrives(ExpressionSyntax value, RuleContext context, int hops) => OperandSyntax.Stripped(value) switch
    {
        ElementAccessExpressionSyntax element => Arrives(element.Expression, context, hops),
        ConditionalAccessExpressionSyntax access => Arrives(access.WhenNotNull, context, hops),
        PostfixUnaryExpressionSyntax asserted => Arrives(asserted.Operand, context, hops),
        InvocationExpressionSyntax call => IsKept(call.Expression, context, hops),
        var name => IsFromCaller(context.SymbolOf(name), context, hops),
    };

    private static bool IsKept(ExpressionSyntax callee, RuleContext context, int hops) =>
        Keeping.Contains(CallSyntax.NameOf(callee)) && CallSyntax.ReceiverOf(callee) is { } receiver && ArrivesAsText(receiver, context, hops);

    private static bool IsFromCaller(ISymbol? symbol, RuleContext context, int hops) => symbol switch
    {
        IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.Constructor } } => false,
        IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.AnonymousFunction } } item => IsCallerItem(item, context, hops),
        IParameterSymbol parameter => PrivateCallers.HandOutsideText(parameter, context, hops),
        IPropertySymbol { IsStatic: false, SetMethod: not null } => true,
        ILocalSymbol local => TextWalks.LoopSource(local, context) is { } source && Arrives(source, context, hops),
        _ => false,
    };

    private static bool IsCallerItem(IParameterSymbol item, RuleContext context, int hops)
    {
        if (TextWalks.Find(item, context) is not { } walk)
            return true;

        return CallSyntax.ReceiverOf(walk.Expression) is { } source && Arrives(source, context, hops);
    }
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

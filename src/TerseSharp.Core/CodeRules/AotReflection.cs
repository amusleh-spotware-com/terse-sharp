using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AotReflection
{
    private const string ReadMember = "a switch or a dictionary from the name to a delegate that uses the member";

    private static readonly FrozenDictionary<string, string> Fixes = new Dictionary<string, string>
    {
        ["GetType"] = "a switch or a dictionary from the name to typeof(T)",
        ["GetMethod"] = ReadMember,
        ["GetProperty"] = ReadMember,
        ["GetField"] = ReadMember,
        ["GetEvent"] = ReadMember,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.AotSafety, [SyntaxKind.InvocationExpression], Judge)];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: not LiteralExpressionSyntax and var name }, ..] } call || !Fixes.TryGetValue(CallSyntax.NameOf(call.Expression), out var fix))
            return [];

        if (!AotScope.Modes(context).LosesMembers || AotScope.IsDeclared(call))
            return [];

        return context.Model is null || (IsComputedText(name, context) && IsLookup(call, context))
            ? [new(RuleGuards.Shown(call) + " uses a name that publishing cannot see, so its target may be removed", fix)]
            : [];
    }

    private static bool IsLookup(InvocationExpressionSyntax call, RuleContext context) => context.SymbolOf(call) is IMethodSymbol method && RuleGuards.FullName(method.ContainingType) switch
    {
        "System.Reflection.Assembly" => true,
        "System.Type" => method.IsStatic || IsUnknownType(CallSyntax.ReceiverOf(call.Expression), context),
        _ => false,
    };

    private static bool IsUnknownType(ExpressionSyntax? receiver, RuleContext context) => (receiver is null ? null : context.SymbolOf(receiver)) switch
    {
        IMethodSymbol { Name: nameof(GetType), ContainingType.SpecialType: SpecialType.System_Object } => receiver is InvocationExpressionSyntax read && IsOfOpenType(read, context),
        IParameterSymbol parameter => !IsAnnotated(parameter),
        _ => false,
    };

    private static bool IsOfOpenType(InvocationExpressionSyntax read, RuleContext context) =>
        CallSyntax.ReceiverOf(read.Expression) is { } item && !IsAnnotated(context.TypeOf(item));

    private static bool IsComputedText(ExpressionSyntax name, RuleContext context) =>
        context.TypeOf(name) is { SpecialType: SpecialType.System_String } && !context.ConstantOf(name).HasValue && !IsTraced(context.SymbolOf(name), context);

    private static bool IsTraced(ISymbol? name, RuleContext context) => name is ILocalSymbol { DeclaringSyntaxReferences: [var declared] }
        ? declared.GetSyntax(context.Token) is VariableDeclaratorSyntax { Initializer.Value: var start } && context.ConstantOf(start).HasValue
        : IsAnnotated(name);

    private static bool IsAnnotated(ISymbol? symbol) =>
        symbol?.GetAttributes().Any(static attribute => RuleGuards.IsNamed(attribute.AttributeClass, "System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembersAttribute")) is true;
}

using System.Collections.Immutable;
using System.IO.Pipes;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class OpenPipeShapes
{
    private const string OwnerOnly = "PipeOptions.CurrentUserOnly";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SecurityBasics, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Opened),
    ];

    private static ImmutableArray<RuleHit> Opened(SyntaxNode node, RuleContext context)
    {
        if (CreatedTypes.NameOf(node) is not "NamedPipeServerStream")
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(node) is IMethodSymbol target && IsOpen(target, context) && FixFor(node, target, context) is { } fix
            ? [new("any account on the machine can open this pipe", fix) { Advisory = true }]
            : [];
    }

    private static bool IsOpen(IMethodSymbol target, RuleContext context) =>
        IsNamedPipe(target) && context.Resolves("System.IO.Pipes.PipeOptions", nameof(PipeOptions.CurrentUserOnly));

    private static bool IsNamedPipe(IMethodSymbol target) =>
        RuleGuards.IsNamed(target.ContainingType, "System.IO.Pipes.NamedPipeServerStream")
        && target.Parameters is [{ Name: "pipeName" }, ..]
        && !target.Parameters.Any(static parameter => parameter.Name is "pipeSecurity");

    private static string? FixFor(SyntaxNode node, IMethodSymbol target, RuleContext context)
    {
        if (CallArguments.Find(node, target, "options") is not { } options)
            return "use the constructor that takes options and pass " + OwnerOnly;

        return context.ConstantOf(options).Value switch
        {
            0 => "pass " + OwnerOnly + " as the options",
            int given when (given & (int)PipeOptions.CurrentUserOnly) is 0 => "pass " + RuleGuards.Shown(options) + " | " + OwnerOnly,
            _ => null,
        };
    }
}

internal static class OpenPatternShapes
{
    private const string Engine = "System.Text.RegularExpressions.Regex";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SecurityBasics, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression, SyntaxKind.InvocationExpression], Matched),
    ];

    private static ImmutableArray<RuleHit> Matched(SyntaxNode node, RuleContext context)
    {
        if (!UsesRegex(node))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(node) is IMethodSymbol target && CanBacktrack(node, target, context) && OutsidePattern(node, target, context) is { } pattern
            ? [new("runs a pattern from " + RuleGuards.Shown(pattern) + " with no time limit", FixFor(node, target, context)) { Advisory = true }]
            : [];
    }

    private static bool UsesRegex(SyntaxNode node) => node is InvocationExpressionSyntax call
        ? CallSyntax.ReceiverOf(call.Expression) is { } receiver && CallSyntax.NameOf(receiver) is "Regex"
        : CreatedTypes.NameOf(node) is "Regex";

    private static bool CanBacktrack(SyntaxNode node, IMethodSymbol target, RuleContext context) =>
        IsUntimed(target) && (CallArguments.Find(node, target, "options") is not { } options || AllowBacktracking(options, context));

    private static bool AllowBacktracking(ExpressionSyntax options, RuleContext context) =>
        context.ConstantOf(options).Value is int given && (given & (int)RegexOptions.NonBacktracking) is 0;

    private static bool IsUntimed(IMethodSymbol target) =>
        RuleGuards.IsNamed(target.ContainingType, Engine) && !target.Parameters.Any(static parameter => parameter.Name is "matchTimeout");

    private static ExpressionSyntax? OutsidePattern(SyntaxNode node, IMethodSymbol target, RuleContext context) =>
        CallArguments.Find(node, target, "pattern") is { } pattern
            ? BuiltText.Parts(pattern, context).Select(static part => part.Value).FirstOrDefault(value => value is not null && IsHandedIn(value, context) && TextOrigins.IsOutside(value, context))
            : null;

    private static bool IsHandedIn(ExpressionSyntax value, RuleContext context) =>
        context.SymbolOf(OperandSyntax.Stripped(value)) is IParameterSymbol parameter && TextWalks.Find(parameter, context) is null;

    private static string FixFor(SyntaxNode node, IMethodSymbol target, RuleContext context)
    {
        var added = CallArguments.Find(node, target, "options") is null ? "add RegexOptions.None and TimeSpan.FromSeconds(1) as the last arguments" : "add TimeSpan.FromSeconds(1) as the last argument";
        var timed = added + " and catch RegexMatchTimeoutException";

        return context.Resolves("System.Text.RegularExpressions.RegexOptions", nameof(RegexOptions.NonBacktracking))
            ? timed + ", or use RegexOptions.NonBacktracking if the pattern has no lookaround or backreference"
            : timed;
    }
}

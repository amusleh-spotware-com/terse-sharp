using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ProcessArgumentShapes
{
    private const string StartInfo = "System.Diagnostics.ProcessStartInfo";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SecurityBasics, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Created),
        new(PolicyRule.SecurityBasics, [SyntaxKind.InvocationExpression], Started),
        new(PolicyRule.SecurityBasics, [SyntaxKind.SimpleAssignmentExpression], Assigned),
    ];

    private static ImmutableArray<RuleHit> Created(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax creation || CreatedTypes.NameOf(creation) is not "ProcessStartInfo")
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return RuleGuards.IsNamed(context.TypeOf(creation), StartInfo) ? Judged(ProcessSite.Created(creation, context), context) : [];
    }

    private static ImmutableArray<RuleHit> Started(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments.Count: > 1 } start || CallSyntax.NameOf(start.Expression) is not "Start")
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(start) is IMethodSymbol target && RuleGuards.IsNamed(target.ContainingType, "System.Diagnostics.Process")
            ? Judged(ProcessSite.Started(start, target, context), context)
            : [];
    }

    private static ImmutableArray<RuleHit> Assigned(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Arguments", Expression: var receiver } } assignment)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return RuleGuards.IsNamed(context.TypeOf(receiver), StartInfo) ? Judged(ProcessSite.Assigned(assignment, receiver, context), context) : [];
    }

    private static ImmutableArray<RuleHit> Judged(ProcessSite site, RuleContext context)
    {
        if (ShellCode.JoinedIn(site, context) is { } code)
            return [new("joins " + code.Shown + " into a command that " + site.Program + " runs", "start the program itself and pass " + code.Shown + " through ArgumentList, so that no shell reads it")];

        return JoinedArgument(site, context) is { } joined
            ? [new("joins " + joined.Shown + " into one Arguments string", "add each argument to ArgumentList, which quotes " + joined.Shown) { Advisory = true }]
            : [];
    }

    private static JoinedText? JoinedArgument(ProcessSite site, RuleContext context) =>
        site.Text is { } text && !ReadsRawText(site.Program) && context.Resolves(StartInfo, "ArgumentList")
            ? BuiltText.Outside(text, context).FirstOrDefault(static part => !part.IsFragment)
            : null;

    private static bool ReadsRawText(string program) => program.ToLowerInvariant() is "cmd" or "explorer" or "msiexec" or "rundll32";
}

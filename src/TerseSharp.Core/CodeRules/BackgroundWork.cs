using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class BackgroundWork
{
    private static readonly FrozenSet<string> Starters = FrozenSet.Create(
        StringComparer.Ordinal,
        "System.Threading.Tasks.Task.Run",
        "System.Threading.Tasks.TaskFactory.StartNew",
        "System.Threading.Tasks.Task.ContinueWith",
        "System.Threading.Tasks.Task`1.ContinueWith",
        "Microsoft.AspNetCore.SignalR.Client.HubConnection.On",
        "Microsoft.AspNetCore.SignalR.Client.HubConnectionExtensions.On");

    public static string? StarterOf(SyntaxNode work, RuleContext context) => work.Parent switch
    {
        ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call } when IsStarted(call, context) => RuleGuards.Shown(call.Expression),
        ArgumentSyntax { Parent.Parent: BaseObjectCreationExpressionSyntax created } when IsTimer(created, context) => "a System.Threading.Timer callback",
        AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.AddAssignmentExpression, Left: MemberAccessExpressionSyntax raised } when IsElapsed(raised, context) => RuleGuards.Shown(raised),
        _ => null,
    };

    private static bool IsStarted(InvocationExpressionSyntax call, RuleContext context) =>
        CallSyntax.NameOf(call.Expression) is "Run" or "StartNew" or "ContinueWith" or "On" && !KeepsContext(call) && IsStarter(call, context);

    private static bool IsStarter(InvocationExpressionSyntax call, RuleContext context) => context.Model is null
        || (context.SymbolOf(call) is IMethodSymbol { ContainingType: { } owner } called && Starters.Contains(RuleGuards.FullName(owner) + "." + called.Name));

    private static bool KeepsContext(InvocationExpressionSyntax call) => call.ArgumentList.Arguments.Any(static argument =>
        argument.Expression is InvocationExpressionSyntax scheduler && CallSyntax.NameOf(scheduler.Expression) is "FromCurrentSynchronizationContext");

    private static bool IsTimer(BaseObjectCreationExpressionSyntax created, RuleContext context) =>
        context.Model is null || RuleGuards.IsNamed(context.TypeOf(created), "System.Threading.Timer");

    private static bool IsElapsed(MemberAccessExpressionSyntax raised, RuleContext context) =>
        raised.Name.Identifier.ValueText is "Elapsed"
        && (context.Model is null || RuleGuards.IsNamed(context.TypeOf(raised.Expression), "System.Timers.Timer"));
}

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LibraryChannels
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.LibraryMisuse, [SyntaxKind.InvocationExpression], Opened)];

    private static ImmutableArray<RuleHit> Opened(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || CallSyntax.NameOf(call.Expression) is not "ForAddress" || !LibraryNames.RunsOften(call, context))
            return [];

        if (LocalUses.VariableOf(call) is not { } channel)
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return RuleGuards.IsNamed(context.SymbolOf(call)?.ContainingType, "Grpc.Net.Client.GrpcChannel") && IsUsedUp(channel, context, 0)
            ? [new("opens a new gRPC connection for " + channel.Identifier.ValueText + " on every call", "keep one channel in a field, or register the client with AddGrpcClient, a channel is safe to share") { Advisory = true }]
            : [];
    }

    private const int Deepest = 4;

    private static bool IsUsedUp(VariableDeclaratorSyntax variable, RuleContext context, int hops) => hops <= Deepest
        && LocalUses.UsesOf(variable, context).All(use => LibraryNames.IsReceiver(use) || IsSpentClient(use, context, hops));

    private static bool IsSpentClient(IdentifierNameSyntax use, RuleContext context, int hops) =>
        use.Parent is ArgumentSyntax { Parent.Parent: BaseObjectCreationExpressionSyntax client } && IsSpent(client, context, hops);

    private static bool IsSpent(BaseObjectCreationExpressionSyntax client, RuleContext context, int hops) =>
        LibraryNames.IsReceiver(client) || (LocalUses.VariableOf(client) is { } kept && IsUsedUp(kept, context, hops + 1));
}

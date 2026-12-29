using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetRegistrations
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.AspNetCore, [SyntaxKind.InvocationExpression], Repeated),
        new(PolicyRule.AspNetCore, [SyntaxKind.InvocationExpression], Late),
    ];

    private static ImmutableArray<RuleHit> Repeated(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: GenericNameSyntax name } } call || !IsPlainRegistration(call) || !FollowsClient(call))
            return [];

        return context.Model is null || AspNetTypes.IsDeclaredIn(context.SymbolOf(call), AspNetTypes.Services)
            ? [new(name + " comes after AddHttpClient and wins, so " + name.TypeArgumentList.Arguments[^1] + " gets an HttpClient without its settings", "delete " + name + "(), AddHttpClient registers it already")]
            : [];
    }

    private static bool IsPlainRegistration(InvocationExpressionSyntax call) =>
        CallSyntax.NameOf(call.Expression) is "AddTransient" or "AddScoped" or "AddSingleton" && AspNetChains.IsBare(call);

    private static bool FollowsClient(InvocationExpressionSyntax call) => AspNetChains
        .Calls(AspNetChains.ScopeOf(call), "AddHttpClient")
        .Any(client => client.ArgumentList.SpanStart < call.ArgumentList.SpanStart && IsSameService(client, call) && AspNetChains.SharesRoot(client, call));

    private static bool IsSameService(InvocationExpressionSyntax client, InvocationExpressionSyntax call) =>
        (AspNetChains.TypesOf(client), AspNetChains.TypesOf(call)) is ([var service, ..] types, [var other, ..] others)
        && ValueShapes.Same(service, other)
        && ValueShapes.Same(types[^1], others[^1]);

    private static ImmutableArray<RuleHit> Late(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Services", Expression: IdentifierNameSyntax builder } } access } call)
            return [];

        if (!Adds(access.Name.Identifier.ValueText) || !FollowsBuild(call, builder))
            return [];

        return context.Model is null || AspNetTypes.IsAny(context.TypeOf(builder), "Microsoft.AspNetCore.Builder.WebApplicationBuilder", "Microsoft.Extensions.Hosting.HostApplicationBuilder")
            ? [new(RuleGuards.Shown(access) + " comes after " + builder + ".Build(), which closes the service collection, so it throws", "move it above " + builder + ".Build()")]
            : [];
    }

    private static bool Adds(string name) =>
        name.StartsWith("Add", StringComparison.Ordinal) || name.StartsWith("TryAdd", StringComparison.Ordinal) || name.StartsWith("Configure", StringComparison.Ordinal);

    private static bool FollowsBuild(InvocationExpressionSyntax call, IdentifierNameSyntax builder) =>
        call.FirstAncestorOrSelf<StatementSyntax>() is { } statement
        && AspNetChains.StatementsBeside(statement).TakeWhile(other => other != statement).Any(other => Builds(other, builder))
        && !LocalOrigins.IsWritten(ValueShapes.MemberOf(builder), builder);

    private static bool Builds(StatementSyntax statement, IdentifierNameSyntax builder) =>
        statement is LocalDeclarationStatementSyntax or ExpressionStatementSyntax
        && ExceptionSyntax.Within(statement).Any(node => node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Build", Expression: IdentifierNameSyntax built } } && ValueShapes.Same(built, builder));
}

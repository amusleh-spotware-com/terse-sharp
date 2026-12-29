using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetKeptScopes
{
    private const string Snapshot = "Microsoft.Extensions.Options.IOptionsSnapshot`1";

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.AspNetCore, [SyntaxKind.Parameter], Injected)];

    private static ImmutableArray<RuleHit> Injected(SyntaxNode node, RuleContext context)
    {
        if (node is not ParameterSyntax { Type: { } declared, Parent.Parent: TypeDeclarationSyntax or ConstructorDeclarationSyntax } parameter)
            return [];

        if (LifetimeScope.Owner(parameter) is not { } owner || !MayLast(owner, parameter))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return !context.IsTest && AspNetTypes.IsAny(context.TypeOf(declared), SharedContexts.DbContext, Snapshot) && Repair(owner, parameter, context) is { } fix
            ? [new(owner.Identifier.ValueText + " is created once and keeps the scoped " + RuleGuards.Shown(declared) + " " + parameter.Identifier.ValueText, fix)]
            : [];
    }

    private static bool MayLast(TypeDeclarationSyntax owner, ParameterSyntax parameter) =>
        TakesNext(parameter) || owner.BaseList?.Types.Any(static type => MayBeHosted(LifetimeScope.TypeName(type.Type))) is true;

    private static bool MayBeHosted(string name) =>
        name.Contains("Hosted", StringComparison.Ordinal) || name.Contains("Background", StringComparison.Ordinal);

    private static bool TakesNext(ParameterSyntax parameter) =>
        parameter.Parent is ParameterListSyntax list && list.Parameters.Any(static other => other.Type is { } type && LifetimeScope.TypeName(type) is "RequestDelegate");

    private static string? Repair(TypeDeclarationSyntax owner, ParameterSyntax parameter, RuleContext context)
    {
        var type = context.DeclaredBy(owner) as INamedTypeSymbol;
        var isHosted = RuleGuards.IsOrDerivesFrom(type, AspNetTypes.HostedService);

        if (!isHosted && !(TakesNext(parameter) && HasInvoke(type)))
            return null;

        if (RuleGuards.IsNamed(context.TypeOf(parameter.Type!), Snapshot))
            return "take IOptionsMonitor and read CurrentValue where it is needed";

        return isHosted
            ? "take IServiceScopeFactory and resolve " + RuleGuards.Shown(parameter.Type!) + " in a scope of its own for each run"
            : "make " + parameter.Identifier.ValueText + " a parameter of InvokeAsync, which gets a new one per request";
    }

    private static bool HasInvoke(INamedTypeSymbol? type) =>
        type is not null && !(type.GetMembers("InvokeAsync").IsEmpty && type.GetMembers("Invoke").IsEmpty);
}

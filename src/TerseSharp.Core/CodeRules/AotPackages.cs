using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AotPackages
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.AotSafety, [SyntaxKind.UsingDirective], Imported),
        new(PolicyRule.AotSafety, [SyntaxKind.InvocationExpression], Scanned),
    ];

    private static ImmutableArray<RuleHit> Imported(SyntaxNode node, RuleContext context)
    {
        if (node is not UsingDirectiveSyntax { Alias: null, Name: IdentifierNameSyntax { Identifier.ValueText: "Dapper" } } || !AotScope.Modes(context).LosesMembers)
            return [];

        return context.Model is null || NeedsReflection(context)
            ? [new("Dapper maps rows with code it makes at run time", "add Dapper.AOT and [module: DapperAot], or read the rows with a DbDataReader") { Advisory = true }]
            : [];
    }

    private static bool NeedsReflection(RuleContext context) =>
        context.References("Dapper.SqlMapper") && !context.References("Dapper.DapperAotAttribute");

    private static ImmutableArray<RuleHit> Scanned(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || !IsScan(CallSyntax.NameOf(call.Expression)))
            return [];

        if (!AotScope.Modes(context).LosesMembers || AotScope.IsDeclared(call))
            return [];

        return context.Model is null || RuleGuards.IsNamed(context.SymbolOf(call)?.ContainingType, "Microsoft.Extensions.DependencyInjection.MediatRServiceConfiguration")
            ? [new("MediatR searches the assembly for handlers, and publishing may remove them", "register each handler by its type") { Advisory = true }]
            : [];
    }

    private static bool IsScan(string name) =>
        name is "RegisterServicesFromAssembly" or "RegisterServicesFromAssemblies" or "RegisterServicesFromAssemblyContaining";
}

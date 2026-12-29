using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EagerLoopShapes
{
    private static readonly FrozenDictionary<string, string> Lazy = new Dictionary<string, string>
    {
        [nameof(File.ReadAllLines)] = nameof(File.ReadLines),
        [nameof(Directory.GetFiles)] = nameof(Directory.EnumerateFiles),
        [nameof(Directory.GetDirectories)] = nameof(Directory.EnumerateDirectories),
        [nameof(Directory.GetFileSystemEntries)] = nameof(Directory.EnumerateFileSystemEntries),
    }.ToFrozenDictionary();

    private static readonly FrozenSet<string> Apart = new[] { "System", "System.Linq", "System.Text", "System.Globalization", "System.Collections.Generic" }.ToFrozenSet(StringComparer.Ordinal);

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.LinqWaste, [SyntaxKind.ForEachStatement], Copied),
        new(PolicyRule.LinqWaste, [SyntaxKind.ForEachStatement], Listed),
    ];

    private static ImmutableArray<RuleHit> Copied(SyntaxNode node, RuleContext context)
    {
        if (node is not ForEachStatementSyntax loop || LinqCalls.SourceOf(loop.Expression) is not { } source)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return LinqCalls.IsPlainCopy(loop.Expression, source, context) && SourceRoot.IsSettled(source, loop.Statement, context)
            ? [new("copies " + RuleGuards.Shown(source) + " only to loop over the copy", "foreach (" + RuleGuards.Shown(loop.Type) + " " + loop.Identifier.ValueText + " in " + RuleGuards.Shown(source) + ")")]
            : [];
    }

    private static ImmutableArray<RuleHit> Listed(SyntaxNode node, RuleContext context)
    {
        if (node is not ForEachStatementSyntax { Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } list } loop || !Lazy.TryGetValue(access.Name.Identifier.ValueText, out var lazy))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsFileCall(list, context) && QuietCode.IsQuiet(loop.Statement, context) && LeavesFilesAlone(loop.Statement, context)
            ? [new("loads everything " + RuleGuards.Shown(list) + " returns before the loop starts", RuleGuards.Shown(access.Expression) + "." + lazy + RuleGuards.Shown(list.ArgumentList))]
            : [];
    }

    private static bool IsFileCall(InvocationExpressionSyntax list, RuleContext context) =>
        context.SymbolOf(list) is IMethodSymbol { IsStatic: true, ContainingType: var owner } && (RuleGuards.IsNamed(owner, "System.IO.File") || RuleGuards.IsNamed(owner, "System.IO.Directory"));

    private static bool LeavesFilesAlone(StatementSyntax body, RuleContext context) => body.DescendantNodes()
        .Where(static node => node is SimpleNameSyntax or BaseObjectCreationExpressionSyntax)
        .Select(context.SymbolOf)
        .OfType<IMethodSymbol>()
        .All(static method => !method.DeclaringSyntaxReferences.IsEmpty || IsApart(method));

    private static bool IsApart(IMethodSymbol method) => method switch
    {
        { ContainingType.Name: nameof(Path) } => true,
        { ContainingType.Name: nameof(File), Name: var name } => name.StartsWith("Read", StringComparison.Ordinal) || name.StartsWith("Exists", StringComparison.Ordinal),
        _ => Apart.Contains(method.ContainingNamespace.ToDisplayString()),
    };
}

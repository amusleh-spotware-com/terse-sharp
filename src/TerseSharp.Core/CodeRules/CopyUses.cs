using System.Collections.Frozen;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal enum CopyNeed
{
    Nothing,
    QuietSource,
    SettledCall,
    SettledChain,
}

internal static class CopyUses
{
    private const int Property = -1;

    private static readonly FrozenDictionary<(string Member, int Arguments), CopyNeed> Needs = new Dictionary<(string Member, int Arguments), CopyNeed>
    {
        [(nameof(List<>.Count), Property)] = CopyNeed.Nothing,
        [(nameof(Array.Length), Property)] = CopyNeed.Nothing,
        [(nameof(Enumerable.Count), 0)] = CopyNeed.Nothing,
        [(nameof(Enumerable.ToArray), 0)] = CopyNeed.Nothing,
        [(nameof(Enumerable.ToList), 0)] = CopyNeed.Nothing,
        [(nameof(Enumerable.Any), 0)] = CopyNeed.QuietSource,
        [(nameof(Enumerable.First), 0)] = CopyNeed.QuietSource,
        [(nameof(Enumerable.Count), 1)] = CopyNeed.SettledCall,
        [(nameof(Enumerable.Any), 1)] = CopyNeed.SettledCall,
        [(nameof(Enumerable.First), 1)] = CopyNeed.SettledCall,
        [(nameof(List<>.ForEach), 1)] = CopyNeed.SettledCall,
        [(nameof(Enumerable.Where), 1)] = CopyNeed.SettledChain,
    }.ToFrozenDictionary();

    public static CopyNeed? NeedOf(MemberAccessExpressionSyntax access) =>
        Needs.TryGetValue((access.Name.Identifier.ValueText, CallOf(access)?.ArgumentList.Arguments.Count ?? Property), out var need) ? need : null;

    public static InvocationExpressionSyntax? CallOf(MemberAccessExpressionSyntax access) => access.Parent as InvocationExpressionSyntax;

    public static string FixOf(MemberAccessExpressionSyntax access, ExpressionSyntax source, RuleContext context)
    {
        var text = RuleGuards.Shown(source);

        return (access.Name.Identifier.ValueText, CallOf(access)) switch
        {
            (nameof(Enumerable.Count) or nameof(Array.Length), null or { ArgumentList.Arguments: [] }) => text + "." + (CountedSource.SizeOf(context.TypeOf(source)) ?? "Count()"),
            (nameof(List<>.ForEach), { ArgumentList.Arguments: [{ Expression: var action }] }) => "foreach (var " + (LambdaParts.From(action)?.Parameter ?? "item") + " in " + text + ")",
            (var name, { } call) => ChainText.Called(source, name + RuleGuards.Shown(call.ArgumentList)),
            _ => text,
        };
    }
}

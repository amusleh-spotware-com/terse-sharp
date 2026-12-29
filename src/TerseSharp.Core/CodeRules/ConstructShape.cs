using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core.CodeRules;

internal sealed record ConstructShape(string Name, ImmutableArray<SyntaxKind> Kinds, Func<SyntaxNode, RuleContext, ImmutableArray<RuleHit>> Judge)
{
    public bool Syntactic { get; init; }

    public CodeRule Rule => new(PolicyRule.BannedConstructs, Kinds, Judged) { Syntactic = Syntactic, Shape = Name };

    public static ConstructShape Plain(string name, ImmutableArray<SyntaxKind> kinds, Func<SyntaxNode, ImmutableArray<RuleHit>> judge) =>
        new(name, kinds, (node, _) => judge(node)) { Syntactic = true };

    private ImmutableArray<RuleHit> Judged(SyntaxNode node, RuleContext context)
    {
        var asked = context.Options.Bans.Constructs.GetValueOrDefault(Name);
        var limit = context.Options.Limit(PolicyRule.BannedConstructs).Action;
        var action = asked < limit ? asked : limit;

        return action is PolicyAction.Off ? [] : [.. Judge(node, context).Select(hit => hit with { Action = action })];
    }
}

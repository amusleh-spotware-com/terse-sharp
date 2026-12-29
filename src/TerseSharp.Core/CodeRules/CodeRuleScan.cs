using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core.CodeRules;

internal static class CodeRuleScan
{
    private static readonly ConditionalWeakTable<PolicyOptions, FrozenDictionary<SyntaxKind, ImmutableArray<CodeRule>>> Enforced = [];

    public static bool NeedsModel(SyntaxNode root, PolicyOptions options, string path)
    {
        var candidates = new RuleContext(options, null) { Path = path };

        return Matches(root, candidates, static rule => !rule.Syntactic).Any();
    }

    public static IReadOnlyList<PolicyFinding> Findings(SyntaxNode root, RuleContext context, PolicyMatch? match) =>
    [
        .. Matches(root, context, rule => rule.Syntactic || context.Model is not null)
            .Select(found => Finding(found, context, match))
            .OfType<PolicyFinding>(),
    ];

    private static IEnumerable<RuleMatch> Matches(SyntaxNode root, RuleContext context, Func<CodeRule, bool> runs)
    {
        var rules = Enforced.GetValue(context.Options, ByKind);

        if (rules.Count is 0)
            return [];

        return root.DescendantNodesAndSelf(descendIntoTrivia: false).SelectMany(node =>
            rules.TryGetValue(node.Kind(), out var judges)
                ? judges.Where(runs).SelectMany(rule => Judged(rule, node, context))
                : []);
    }

    private static IEnumerable<RuleMatch> Judged(CodeRule rule, SyntaxNode node, RuleContext context)
    {
        try
        {
            return rule.Judge(node, context).Select(hit => new RuleMatch(rule, node, hit));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            context.Notes.TryAdd(string.Create(CultureInfo.InvariantCulture, $"{PolicyRules.Of(rule.Rule).Key} did not judge {context.Path}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1} - {exception.GetType().Name}: {exception.Message}"), 0);

            return [];
        }
    }

    private static FrozenDictionary<SyntaxKind, ImmutableArray<CodeRule>> ByKind(PolicyOptions options) => CodeRuleCatalog.All
        .Where(rule => options.Enforces(rule.Rule))
        .SelectMany(static rule => rule.Kinds.Select(kind => (Kind: kind, Rule: rule)))
        .GroupBy(static entry => entry.Kind, static entry => entry.Rule)
        .ToFrozenDictionary(static group => group.Key, static group => group.ToImmutableArray());

    private static PolicyFinding? Finding(RuleMatch found, RuleContext context, PolicyMatch? match)
    {
        var rule = found.Rule.Rule;
        var action = found.Hit.Action ?? context.Options.Limit(rule).Action;

        if (action is PolicyAction.Off)
            return null;

        var node = found.Hit.At ?? found.Node;
        var position = node.SyntaxTree.GetLineSpan(found.Hit.Span ?? node.Span).StartLinePosition;

        return new(rule, found.Hit.Advisory ? PolicyAction.Warn : action, context.Path, position.Line + 1, position.Character + 1, DeclarationName.Of(node), found.Hit.Measured, "", "")
        {
            Fix = found.Hit.Fix,
            Shape = found.Hit.Shape ?? found.Rule.Shape,
            Override = match?.Label(rule),
        };
    }
}

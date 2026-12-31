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
        var rules = Enforced.GetValue(options, ByKind);

        if (rules.Count is 0)
            return false;

        var candidates = new RuleContext(options, null) { Path = path };

        foreach (var node in root.DescendantNodesAndSelf(descendIntoTrivia: false))
        {
            if (rules.TryGetValue(node.Kind(), out var judges) && IsCandidate(judges, node, candidates))
                return true;
        }

        return false;
    }

    public static IReadOnlyList<PolicyFinding> Findings(SyntaxNode root, RuleContext context, PolicyMatch? match)
    {
        var rules = Enforced.GetValue(context.Options, ByKind);
        List<PolicyFinding> findings = [];

        if (rules.Count is 0)
            return findings;

        foreach (var node in root.DescendantNodesAndSelf(descendIntoTrivia: false))
        {
            if (rules.TryGetValue(node.Kind(), out var judges) && Matches(judges, node, context) is { Length: > 0 } matches)
                findings.AddRange(matches.Select(found => Finding(found, context, match)).OfType<PolicyFinding>());
        }

        return findings;
    }

    private static bool IsCandidate(ImmutableArray<CodeRule> judges, SyntaxNode node, RuleContext context)
    {
        foreach (var rule in judges)
        {
            if (!rule.Syntactic && !Judged(rule, node, context).IsDefaultOrEmpty)
                return true;
        }

        return false;
    }

    private static RuleMatch[] Matches(ImmutableArray<CodeRule> judges, SyntaxNode node, RuleContext context)
    {
        RuleMatch[] matches = [];

        foreach (var rule in judges)
        {
            if ((rule.Syntactic || context.Model is not null) && Judged(rule, node, context) is { IsDefaultOrEmpty: false } hits)
                matches = [.. matches, .. hits.Select(hit => new RuleMatch(rule, node, hit))];
        }

        return matches;
    }

    private static ImmutableArray<RuleHit> Judged(CodeRule rule, SyntaxNode node, RuleContext context)
    {
        try
        {
            return rule.Judge(node, context);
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

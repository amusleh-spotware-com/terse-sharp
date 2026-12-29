using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct TextMatch(BannedApi Entry, TextSpan Span, string Shown)
{
    private const int ShownLength = 80;

    public static TextMatch From(BannedApi entry, string text, ValueMatch found)
    {
        var matched = text.AsSpan(found.Index, found.Length);
        var lead = Math.Max(matched.IndexOfAnyExceptWhiteSpace(), 0);
        var shown = matched.Slice(lead, Math.Min(matched.Length - lead, ShownLength));
        var line = shown.IndexOfAny('\r', '\n');

        return new(entry, new TextSpan(found.Index + lead, found.Length - lead), (line < 0 ? shown : shown[..line]).TrimEnd().ToString());
    }

    public string Measured => "writes " + Shown + ", which bans.text forbids";

    public string Fix => Entry.Message ?? "write it without that text";
}

internal static class BannedTextRule
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.BannedText, [SyntaxKind.CompilationUnit], Judge) { Syntactic = true }];

    public static IReadOnlyList<PolicyFinding> Findings(string text, RuleContext context, PolicyMatch? match)
    {
        if (!context.Options.Enforces(PolicyRule.BannedText) || Matches(text, context).ToArray() is not [_, ..] matches)
            return [];

        var lines = SourceText.From(text).Lines;

        return [.. matches.Select(found => Finding(found, lines.GetLinePosition(found.Span.Start), context, match))];
    }

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context) =>
    [
        .. Matches(node.SyntaxTree.ToString(), context).Select(found => new RuleHit(found.Measured, found.Fix)
        {
            At = node.FindToken(found.Span.Start, findInsideTrivia: true).Parent,
            Span = found.Span,
            Action = ActionOf(found, context),
            Shape = found.Entry.Id,
        }),
    ];

    private static PolicyAction ActionOf(TextMatch found, RuleContext context) => BanVerdict.Capped(found.Entry.Action, PolicyRule.BannedText, context.Options);

    private static IEnumerable<TextMatch> Matches(string text, RuleContext context) => context.Options.Bans.Texts
        .Where(entry => entry.Scope.Covers(context.Path))
        .GroupBy(static entry => entry.Id, StringComparer.Ordinal)
        .Select(static layers => layers.Last())
        .Where(static entry => entry.Action is not PolicyAction.Off)
        .SelectMany(entry => Matched(text, entry, context));

    private static List<TextMatch> Matched(string text, BannedApi entry, RuleContext context)
    {
        List<TextMatch> matches = [];

        try
        {
            foreach (var found in TextPattern.For(entry.Id).EnumerateMatches(text))
                matches.Add(TextMatch.From(entry, text, found));
        }
        catch (RegexMatchTimeoutException)
        {
            context.Notes.TryAdd("bans.text: " + entry.Id + " ran past its 1 s limit in " + context.Path + ", so it did not judge the whole file", 0);
        }

        return matches;
    }

    private static PolicyFinding Finding(TextMatch found, LinePosition position, RuleContext context, PolicyMatch? match) =>
        new(PolicyRule.BannedText, ActionOf(found, context), context.Path, position.Line + 1, position.Character + 1, "<file>", found.Measured, "", "")
        {
            Fix = found.Fix,
            Shape = found.Entry.Id,
            Override = match?.Label(PolicyRule.BannedText),
        };
}

using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct LoopSearch(IdentifierNameSyntax List, MemberAccessExpressionSyntax Access, KeyTest Test, SyntaxNode Loop, string Pick)
{
    private const string Asked = "";

    private static readonly FrozenDictionary<string, string> Picks = new Dictionary<string, string>
    {
        [nameof(Enumerable.Any)] = Asked,
        [nameof(List<>.Exists)] = Asked,
        [nameof(List<>.Find)] = nameof(Enumerable.FirstOrDefault),
        [nameof(Enumerable.First)] = nameof(Enumerable.First),
        [nameof(Enumerable.FirstOrDefault)] = nameof(Enumerable.FirstOrDefault),
        [nameof(Enumerable.Single)] = nameof(Enumerable.Single),
        [nameof(Enumerable.SingleOrDefault)] = nameof(Enumerable.SingleOrDefault),
    }.ToFrozenDictionary();

    public string Fix
    {
        get
        {
            var lookup = FreeName.Near(List, "by" + Test.Key.Name.Identifier.ValueText);
            var wanted = RuleGuards.Shown(Test.Wanted);
            var asked = Pick is Asked ? lookup + ".Contains(" + wanted + ")" : lookup + "[" + wanted + "]." + Pick + "()";

            return "var " + lookup + " = " + RuleGuards.Shown(List) + ".ToLookup(" + Test.Selector + "); before the loop, and " + asked + " here";
        }
    }

    public static bool OnlyPicks(SimpleNameSyntax name) => Picks.ContainsKey(name.Identifier.ValueText);

    public static LoopSearch? From(SyntaxNode node) =>
        node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax list } access, ArgumentList.Arguments: [var predicate] }
        && Picks.TryGetValue(access.Name.Identifier.ValueText, out var pick)
        && !EnclosingLoop.EndsWith(node)
        && (KeyTest.From(predicate.Expression), EnclosingLoop.Around(node)) is ({ } test, { } loop)
            ? new(list, access, test, loop, pick)
            : null;
}

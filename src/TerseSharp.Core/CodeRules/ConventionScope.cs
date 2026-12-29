using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace TerseSharp.Core.CodeRules;

internal static class ConventionScope
{
    public const string Paths = "paths";

    public const string Except = "except";

    private static readonly ConditionalWeakTable<PolicyOptions, ConcurrentDictionary<PolicyRule, BanScope>> Built = [];

    public static CodeRule Limited(CodeRule rule)
    {
        var judge = rule.Judge;

        return rule with { Judge = (node, context) => Covers(rule.Rule, context) ? judge(node, context) : [] };
    }

    private static bool Covers(PolicyRule rule, RuleContext context) => Built
        .GetValue(context.Options, static _ => [])
        .GetOrAdd(rule, static (asked, held) => new(held.Settings(asked, Paths), held.Settings(asked, Except)), context)
        .Covers(context.Path);
}

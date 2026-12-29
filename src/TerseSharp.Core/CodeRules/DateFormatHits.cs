using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DateFormatHits
{
    public static ImmutableArray<RuleHit> Find(DateFormatSite site, RuleContext context)
    {
        RuleHit?[] hits = [DateFormatFaults.Find(site.Format, site.Type), Cultural(site), Zulu(site, context)];

        return [.. hits.OfType<RuleHit>()];
    }

    private static RuleHit? Cultural(DateFormatSite site) =>
        site.FollowsCulture && site.Type.Name is not nameof(TimeSpan) && DateFormat.Runs(site.Format).Any(VariesByCulture)
            ? new($"formats {site.Shown} as {DateFormat.Quoted(site.Format)} by the current culture", site.Rendered(""))
            : null;

    private static bool VariesByCulture(FormatRun run) => run is { Letter: ':' or '/' } or { Letter: 'y', Length: > 3 };

    private static RuleHit? Zulu(DateFormatSite site, RuleContext context) =>
        site.Value is { } value && EndsInZulu(site.Format)
            ? Marked(site, DateReads.Origin(value, context), context)
            : null;

    private static RuleHit? Marked(DateFormatSite site, ExpressionSyntax origin, RuleContext context) => (site.Type.Name, DateClock.KindOf(origin, context)) switch
    {
        (nameof(DateTime), ClockKind.Local) => new($"prints Z after {site.Shown}, which is local time", site.Rendered(".ToUniversalTime()")),
        (nameof(DateTimeOffset), _) when !SaysUtc(site, origin, context) => new($"prints Z after {site.Shown}, whose offset is not known to be zero", site.Rendered(".ToUniversalTime()")) { Advisory = true },
        _ => null,
    };

    private static bool EndsInZulu(string format) => format.AsSpan().TrimEnd("'\"") is [.., 'Z'];

    private static bool SaysUtc(DateFormatSite site, ExpressionSyntax origin, RuleContext context) =>
        site.Shown.Contains("utc", StringComparison.OrdinalIgnoreCase) || DateClock.IsUtc(origin, context);
}

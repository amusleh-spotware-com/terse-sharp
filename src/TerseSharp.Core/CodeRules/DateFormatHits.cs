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
        site is { Value: { } value, Type.Name: nameof(DateTime) or nameof(DateTimeOffset) } && EndsInZulu(site.Format) && !SaysUtc(value, context)
            ? Marked(site, DateClock.KindOf(DateReads.Origin(value, context), context))
            : null;

    private static RuleHit Marked(DateFormatSite site, ClockKind kind) => kind is ClockKind.Local
        ? new($"prints Z after {site.Shown}, which is local time", site.Rendered(".ToUniversalTime()"))
        : new($"prints Z after {site.Shown}, which is not known to be UTC", site.Rendered(".ToUniversalTime()")) { Advisory = true };

    private static bool EndsInZulu(string format) => format.AsSpan().TrimEnd("'\"") is [.., 'Z'];

    private static bool SaysUtc(ExpressionSyntax value, RuleContext context) =>
        value.ToString().Contains("utc", StringComparison.OrdinalIgnoreCase) || DateClock.IsUtc(DateReads.Origin(value, context), context);
}

using TerseSharp.Dashboard.Contracts;
using TerseSharp.Server.Reports;

namespace TerseSharp.Server.Dashboard;

internal static class UsageFigures
{
    private const double MedianShare = 0.5;
    private const double SlowShare = 0.95;

    public static Totals Totals(IReadOnlyCollection<IndexedCall> calls, IReadOnlyCollection<BlockEvent> blocks) => new(
        calls.Count,
        calls.Count(static entry => Failed(entry.Call)),
        Tokens(calls),
        Protection(calls, blocks),
        Speed(calls))
    {
        Sessions = calls.Select(static entry => entry.Call.Session).Distinct(StringComparer.Ordinal).Count(),
        Repositories = calls.Select(static entry => entry.Call.Repository).Concat(blocks.Select(static block => block.Repository)).Distinct(StringComparer.Ordinal).Count(),
        MeasuredCalls = calls.Count(static entry => entry.Call.BaselineCharacters is not null),
    };

    public static bool Failed(CallEvent call) => call.Outcome is not CallOutcome.Succeeded;

    public static TokenFlow Tokens(IEnumerable<IndexedCall> calls)
    {
        var flow = TokenFlow.None;

        foreach (var call in calls.Select(static entry => entry.Call))
        {
            var output = Estimated(call.OutputCharacters);

            flow = new(
                flow.Input + Estimated(call.InputCharacters),
                flow.Output + output,
                flow.Baseline + Estimated(call.BaselineCharacters ?? 0),
                flow.Measured + (call.BaselineCharacters is null ? 0 : output));
        }

        return flow;
    }

    public static Protection Protection(IReadOnlyCollection<IndexedCall> calls, IReadOnlyCollection<BlockEvent> blocks)
    {
        RuleFinding[] findings = [.. calls.SelectMany(static entry => entry.Call.Findings)];

        return new(
            calls.Count(static entry => entry.Call.Outcome is nameof(TerseErrorCode.CompileRegression)),
            calls.Count(static entry => entry.Call.Outcome is nameof(TerseErrorCode.PolicyViolation)),
            findings.Where(static finding => finding.Verdict is FindingVerdict.Warned).Sum(static finding => finding.Count),
            findings.Where(static finding => finding.Verdict is not FindingVerdict.Overridden && RuleCatalog.Identified(finding.Id).Security).Sum(static finding => finding.Count),
            blocks.Count)
        {
            RefusedGuesses = calls.Count(static entry => Refused(entry.Call.Outcome)),
        };
    }

    public static Speed Speed(IEnumerable<IndexedCall> calls)
    {
        long[] ordered = [.. calls.Select(static entry => entry.Call.Milliseconds).Order()];

        return new(Ranked(ordered, MedianShare), Ranked(ordered, SlowShare));
    }

    public static long Estimated(long characters) => (characters + 3) / 4;

    public static bool Refused(string outcome) => outcome
        is nameof(TerseErrorCode.AmbiguousSymbol)
        or nameof(TerseErrorCode.AmbiguousWorkspace)
        or nameof(TerseErrorCode.AmbiguousProject)
        or nameof(TerseErrorCode.EditConflict)
        or nameof(TerseErrorCode.OutOfWorkspace)
        or nameof(TerseErrorCode.ReadOnly)
        or nameof(TerseErrorCode.NameTaken);

    private static long Ranked(long[] ordered, double share) => ordered is [] ? 0 : ordered[(int)Math.Ceiling(share * ordered.Length) - 1];
}

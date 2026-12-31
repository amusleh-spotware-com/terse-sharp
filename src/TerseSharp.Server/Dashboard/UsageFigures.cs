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
        Repositories = calls.Select(static entry => entry.Call.Repository).Concat(blocks.Select(static block => block.Repository)).Select(RepositoryIdentity.Key).Distinct(StringComparer.Ordinal).Count(),
        MeasuredCalls = calls.Count(static entry => CallTokens.Baseline(entry.Call) is not null),
        UnattributedCalls = calls.Count(static entry => entry.Unattributed),
    };

    public static bool Failed(CallEvent call) => call.Outcome is not CallOutcome.Succeeded;

    public static TokenFlow Tokens(IEnumerable<IndexedCall> calls)
    {
        var flow = TokenFlow.None;

        foreach (var call in calls.Select(static entry => entry.Call))
        {
            var output = CallTokens.Output(call);
            var baseline = CallTokens.Baseline(call);

            flow = new(
                flow.Input + CallTokens.Input(call),
                flow.Output + output,
                flow.Baseline + (baseline ?? 0),
                flow.Measured + (baseline is null ? 0 : output));
        }

        return flow;
    }

    public static Protection Protection(IReadOnlyCollection<IndexedCall> calls, IReadOnlyCollection<BlockEvent> blocks)
    {
        RuleFinding[] findings = [.. calls.SelectMany(static entry => entry.Call.Findings)];

        return new(
            calls.Count(static entry => Stopped(entry.Call) is nameof(TerseErrorCode.CompileRegression)),
            calls.Count(static entry => Stopped(entry.Call) is nameof(TerseErrorCode.PolicyViolation)),
            findings.Where(static finding => finding.Verdict is FindingVerdict.Warned).Sum(static finding => finding.Count),
            findings.Where(static finding => finding.Verdict is not FindingVerdict.Overridden && RuleCatalog.Identified(finding.Id).Security).Sum(static finding => finding.Count),
            blocks.Count)
        {
            RefusedGuesses = calls.Count(static entry => Stopped(entry.Call) is { } code && Refused(code)),
        };
    }

    public static string? Stopped(CallEvent call) =>
        !call.Preview && (Failed(call) ? call.Outcome : call.RefusedPart) is { } code && Prevents(code) ? code : null;

    public static bool Prevents(string code) =>
        code is nameof(TerseErrorCode.CompileRegression) or nameof(TerseErrorCode.PolicyViolation) || Refused(code);

    public static Speed Speed(IEnumerable<IndexedCall> calls)
    {
        long[] ordered = [.. calls.Select(static entry => entry.Call.Milliseconds).Order()];

        return new(Ranked(ordered, MedianShare), Ranked(ordered, SlowShare));
    }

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

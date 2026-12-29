using System.Collections.Concurrent;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal sealed class PolicyAnalyzerFaults
{
    private const string MemoKey = "policy-analyzer-fault";

    private readonly ConcurrentDictionary<string, byte> seen = [];

    public void Add(DiagnosticAnalyzer analyzer, Exception cause) => seen.TryAdd(
        string.Create(CultureInfo.InvariantCulture, $"analyzer {analyzer.GetType().Name} failed with {cause.GetType().Name}, so its ids were not judged"),
        0);

    public IEnumerable<string> Told(PolicyTarget target)
    {
        foreach (var fault in PolicyAnalyzerNotes.ProjectsOf(target).SelectMany(AnalyzerReadings.Unreadable))
            Add(fault.Analyzer, fault.Cause);

        return seen.Keys.Order(StringComparer.Ordinal).Where(static text => OfferMemo.First(MemoKey, text));
    }
}

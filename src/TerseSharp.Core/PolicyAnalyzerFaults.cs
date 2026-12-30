using System.Collections.Concurrent;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal sealed class PolicyAnalyzerFaults
{
    private const string MemoKey = "policy-analyzer-fault";

    private readonly ConcurrentDictionary<string, byte> seen = [];

    public static string Text(DiagnosticAnalyzer analyzer, Exception cause) =>
        $"analyzer {analyzer.GetType().Name} failed with {cause.GetType().Name}, so its ids were not judged";

    public void Add(DiagnosticAnalyzer analyzer, Exception cause) => seen.TryAdd(Text(analyzer, cause), 0);

    public IEnumerable<string> Told(PolicyTarget target)
    {
        foreach (var fault in PolicyAnalyzerNotes.ProjectsOf(target).SelectMany(PolicyAnalyzerSet.Unreadable))
            Add(fault.Analyzer, fault.Cause);

        return seen.Keys.Order(StringComparer.Ordinal).Where(static text => PrintedOnce.IsDue(MemoKey + text, text));
    }
}

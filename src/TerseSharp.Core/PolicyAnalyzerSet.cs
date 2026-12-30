using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal sealed record PolicyAnalyzerSet(PolicyOptions Options, ImmutableArray<DiagnosticAnalyzer> Analyzers, string[] Absent, string[] Late)
{
    private static readonly ConditionalWeakTable<IReadOnlyList<AnalyzerReference>, PolicyAnalyzerSet> Known = [];
    private static readonly ConditionalWeakTable<IReadOnlyList<AnalyzerReference>, AnalyzerFault[]> Faults = [];

    public static AnalyzerFault[] Unreadable(Project project) =>
        Faults.GetValue(project.AnalyzerReferences, _ => [.. AnalyzerReadings.Unreadable(project)]);

    public static PolicyAnalyzerSet For(Project project, PolicyOptions options)
    {
        if (Known.TryGetValue(project.AnalyzerReferences, out var known) && ReferenceEquals(known.Options, options))
            return known;

        var read = Read(project, options);

        Known.AddOrUpdate(project.AnalyzerReferences, read);

        return read;
    }

    private static PolicyAnalyzerSet Read(Project project, PolicyOptions options)
    {
        var declared = ProjectDiagnostics.Descriptors(project).ToLookup(static descriptor => descriptor.Id, StringComparer.OrdinalIgnoreCase);
        var named = options.Analyzers
            .Where(static entry => entry.Value is not PolicyAction.Off)
            .Select(static entry => entry.Key)
            .Order(StringComparer.Ordinal)
            .ToLookup(declared.Contains);

        return new(options, Producing(project, PolicyAnalyzerIds.From(options)), [.. named[false]], [.. named[true].Where(id => declared[id].All(IsLate))]);
    }

    private static ImmutableArray<DiagnosticAnalyzer> Producing(Project project, PolicyAnalyzerIds wanted)
    {
        var producing = wanted.IsEmpty ? [] : ProjectDiagnostics.Producing(project, wanted.Actions.Keys);

        return producing.IsEmpty ? [] : [.. producing, .. ProjectDiagnostics.Suppressing(project, wanted.Actions.Keys)];
    }

    private static bool IsLate(DiagnosticDescriptor descriptor) =>
        descriptor.CustomTags.Contains(WellKnownDiagnosticTags.CompilationEnd, StringComparer.Ordinal);
}

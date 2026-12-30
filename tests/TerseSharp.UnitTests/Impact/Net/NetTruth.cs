using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests.Impact.Net;

internal static class NetTruth
{
    private static readonly ConditionalWeakTable<Compilation, StrongBox<ImmutableArray<Diagnostic>>> Known = [];

    public static async Task<EditGate.Tally> OfAsync(IEnumerable<Project> projects, CancellationToken cancellationToken)
    {
        var found = ImmutableArray<Diagnostic>.Empty;

        foreach (var project in projects)
        {
            if (await project.GetCompilationAsync(cancellationToken) is { } compilation)
                found = found.AddRange(Known.GetValue(compilation, held => new(held.Clone().GetDiagnostics(cancellationToken))).Value);
        }

        return EditGate.Tallied(found, NetSolution.Root);
    }

    public static string[] Delta(EditGate.Tally before, EditGate.Tally after) =>
        [.. Moved(before.Errors, after.Errors).Concat(Moved(before.Warnings, after.Warnings)).Order(StringComparer.Ordinal)];

    public static bool IsReworded(string[] expected, string[] found)
    {
        const string Inaccessible = " CS0122 ";
        string[] missed = [.. expected.Except(found, StringComparer.Ordinal)];

        return missed.Length == expected.Length - found.Length
            && Array.Exists(missed, static line => line.Contains(Inaccessible, StringComparison.Ordinal))
            && missed.GroupBy(FileOf, StringComparer.Ordinal).All(static file => file.Count(static line => line.StartsWith("+1 ", StringComparison.Ordinal)) == file.Count(static line => line.StartsWith("-1 ", StringComparison.Ordinal)));
    }

    private static string FileOf(string line) => line[(line.IndexOf(" CS", StringComparison.Ordinal) + 8)..line.IndexOf(':', StringComparison.Ordinal)];

    private static IEnumerable<string> Moved(Dictionary<string, int> before, Dictionary<string, int> after) => before.Keys
        .Union(after.Keys, StringComparer.Ordinal)
        .Select(key => (Key: key, Count: after.GetValueOrDefault(key) - before.GetValueOrDefault(key)))
        .Where(static moved => moved.Count is not 0)
        .Select(static moved => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{moved.Count:+0;-0} {moved.Key}"));
}

using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public static class TestScope
{
    private static readonly ConditionalWeakTable<Project, StrongBox<bool>> Verdicts = [];

    public static string Of(Project project) => IsTest(project) ? "test" : "src";

    internal static Project? OwnerOf(Solution? solution, string path) =>
        solution?.GetDocumentIdsWithFilePath(path) is [var id, ..] ? solution.GetProject(id.ProjectId) : null;

    internal static IReadOnlyList<PolicyFinding> Judged(Project? owner, IReadOnlyList<PolicyFinding> found) =>
        owner is not null && found.Any(IsQuietInTests) && IsTest(owner)
            ? [.. found.Where(static finding => !IsQuietInTests(finding))]
            : found;

    private static bool IsQuietInTests(PolicyFinding finding) =>
        finding is { Rule: PolicyRule.DuplicatedLiterals, Override: null };

    internal static bool IsTest(Project project) =>
        Verdicts.GetValue(project, static asked => new(TestFrameworks.AreReferencedBy(asked) || UnrestoredProjects.DeclaresTestPackage(asked))).Value;

    public static string Of(string root, Document document) =>
            GeneratedCode.IsGenerated(root, document.FilePath) ? "gen" : Of(document.Project);

    public static ImmutableArray<string> TestProjectsOf(Solution solution, bool allowDirect)
    {
        var found = ImmutableArray.CreateBuilder<string>();
        var seen = new Dictionary<string, int>(StringComparer.FromComparison(PathBoundary.Comparison));

        foreach (var project in solution.Projects)
        {
            if (project.FilePath is not { Length: > 0 } path || !IsTest(project))
                continue;

            if (seen.TryGetValue(path, out var index))
            {
                found[index] = path;
            }
            else
            {
                seen[path] = found.Count;
                found.Add(allowDirect ? DirectlyRunnable(project) ?? path : path);
            }
        }

        return found.DrainToImmutable();
    }

    private const string InProcessRunner = "xunit.v3.runner.inproc.console";

    private static string? DirectlyRunnable(Project project) =>
        References(project, InProcessRunner)
        && project.OutputFilePath is { Length: > 0 } assembly
        && File.Exists(assembly)
            ? assembly
            : null;


    private static bool References(Project project, string assemblyName) => project.MetadataReferences
        .Select(reference => reference.Display)
        .OfType<string>()
        .Any(display => Path.GetFileNameWithoutExtension(display.AsSpan()).Equals(assemblyName, StringComparison.OrdinalIgnoreCase));
}

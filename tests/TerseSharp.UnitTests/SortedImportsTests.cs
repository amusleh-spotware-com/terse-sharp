using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class SortedImportsTests
{
    private const string Name = "Unsorted.cs";
    private const string Source = "using System.Text;\nusing System.Collections.Immutable;\n\nnamespace Fixture.Trading;\n\ninternal static class Unsorted\n{\n    public static ImmutableArray<StringBuilder> Texts => [];\n}\n";

    [Theory]
    [InlineData("dotnet_sort_system_directives_first = true", FixMode.Ci, "Unsorted.cs  style")]
    [InlineData("dotnet_sort_system_directives_first = true", FixMode.Style, "Unsorted.cs  fixers")]
    [InlineData("dotnet_separate_import_directive_groups = false", FixMode.Ci, "Unsorted.cs  style")]
    [InlineData("indent_size = 4", FixMode.Ci, "clean")]
    [InlineData("dotnet_sort_system_directives_first = true", FixMode.Analyzers, "clean")]
    public async Task CleanupVerify_ForImportsOutOfOrder_NamesTheFileWhenDotnetFormatStyleWould(string setting, FixMode mode, string expected)
    {
        using var files = TemporarySolution.Create();

        await File.WriteAllTextAsync(Path.Combine(files.Root, ".editorconfig"), "root = true\n\n[*.cs]\n" + setting + "\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(files.ProjectDirectory, Name), Source, TestContext.Current.CancellationToken);

        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(files.SolutionPath, TestContext.Current.CancellationToken);

        using var lease = registry.Resolve(null, null).Value!;

        var answer = await FormatService.RunAsync(
            lease.Workspace,
            new FixScope("src/Fixture.Trading/" + Name, ChangedOnly: false),
            new FixRequest(mode, [], DiagnosticSeverity.Info, Verify: true),
            new EditOptions("cleanup", DryRun: false, AllowErrors: false),
            TestContext.Current.CancellationToken);

        Assert.Contains(expected, answer.Value, StringComparison.Ordinal);
    }
}

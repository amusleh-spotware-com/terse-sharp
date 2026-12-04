using System.Collections.Frozen;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class RunInputsTests
{
    private static readonly string Generated = Source("Fixture.Generated", "Fixture.Generated.csproj");

    private static readonly string Generator = Source("Fixture.Generator", "Fixture.Generator.csproj");

    private static readonly string Consumer = Source("Fixture.Generated", "Consumer.cs");

    private static readonly string Analyzer = Source("Fixture.Generator", "StrayNameAnalyzer.cs");

    [Fact]
    public async Task Outside_NamesOnlyTheSourceNoProjectOfTheRunCompiles() =>
        Assert.Equal([Consumer], await OutsideAsync([Generator], [Consumer, Analyzer, Generated, Source("Fixture.Generated", "Unloaded.cs")]));

    [Fact]
    public async Task Outside_ForAnAnalyzerProjectReferencedWithoutItsOutputAssembly_IsEmptyBecauseTheRunBuildsIt() =>
        Assert.Empty(await OutsideAsync([Generated], [Analyzer]));

    [Fact]
    public async Task Outside_ForARunWhoseProjectsAreNotAllKnown_IsEmptySoEveryDocumentStillCounts()
    {
        Assert.Empty(await OutsideAsync([], [Consumer]));
        Assert.Empty(await OutsideAsync([Generator, Source("Fixture.Unknown", "Fixture.Unknown.csproj")], [Consumer]));
    }

    private static string Source(string project, string file) =>
        Path.Combine(Fixtures.RepositoryRoot, "fixtures", "GeneratorSolution", "src", project, file);

    private static async Task<FrozenSet<string>> OutsideAsync(string[] roots, string[] written)
    {
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(Path.Combine(Fixtures.RepositoryRoot, "fixtures", "GeneratorSolution", "GeneratorSolution.slnx"), TestContext.Current.CancellationToken);

        using var lease = registry.Resolve(null, null).Value!;

        return RunInputs.Outside(lease.Workspace.Solution, roots, written);
    }
}

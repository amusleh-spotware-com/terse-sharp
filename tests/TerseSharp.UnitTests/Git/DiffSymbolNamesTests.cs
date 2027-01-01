using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;
using TerseSharp.Core;

namespace TerseSharp.UnitTests.Git;

public sealed partial class DiffSymbolNamesTests
{
    private const string Tricky = """
        namespace Fixture.Tricky;

        public partial class Split
        {
            public int Shared(int left) => left;
            public int Alone() => 1;
            public Split() { }
            partial void Hook();
        }

        public partial class Split { partial void Hook() { } }

        public class Host
        {
            public Host() { }
            public Host(int left) { }
            public int First, Second;
            public event System.Action? Changed;
            public int this[int index] => index;
            public static Host operator +(Host left, Host right) => left;
            public static implicit operator int(Host host) => 1;
            public T Echo<T>(T value) => value;
            public int Over(string text) => 1;
            public int Over(Split split) => 1;
            public int @event() => 1;
            ~Host() { }
            public class Inner { public Inner(int depth) { } public int Deep() => 1; public enum Kind { One, Two } }
        }

        public sealed class Single { public Single(string only) { } }
        public class Box<T> { public T? Value { get; set; } public int Plain() => 1; }
        public record Point(int X, int Y) { public override string ToString() => ""; public int Sum() => X + Y; }
        public interface IShape { int Area(); }
        public class Shape : IShape { int IShape.Area() => 1; public int Area() => 2; }
        public static class Extended { extension(Host host) { public int Grown() => 1; } public static int Old(this Host host) => 1; }
        file class Hidden { public int Secret() => 1; }
        public delegate int Reader(int value);
        """;

    private const string Rest = """
        namespace Fixture.Tricky
        {
            public partial class Split { public int Shared(string right) => 1; public int Extra { get; set; } }
        }

        namespace Fixture.Other
        {
            public class Host { public int Over(string text) => 1; public int Unrelated() => 1; }
            public class Twin { public int Alone() => 1; public class Inner { public int Deep() => 1; } }
        }

        namespace Fixture.Alone { public class Lonely { } }
        """;

    [Fact]
    public async Task MapAsync_ForEveryLine_PrintsTheNameASearchOfTheCompilationsProves()
    {
        using var files = TemporarySolution.Create();

        await File.WriteAllTextAsync(Path.Combine(files.ProjectDirectory, "Tricky.cs"), Tricky, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(files.ProjectDirectory, "Rest.cs"), Rest, TestContext.Current.CancellationToken);

        await AssertNamesAsync(files.SolutionPath);
    }

    [Fact]
    public async Task MapAsync_ForANameDeclaredMoreOftenThanASearchLists_PrintsTheDocumentationId()
    {
        using var files = TemporarySolution.Create();
        var crowd = string.Join('\n', Enumerable.Range(0, 120).Select(static index => $"public class Crowd{index} {{ public void SetUp() {{ }} public int Add(Crowd{index} other) => 1; public Crowd{index}() {{ }} }}"));

        await File.WriteAllTextAsync(Path.Combine(files.ProjectDirectory, "Crowd.cs"), "namespace Fixture.Crowd;\n" + crowd, TestContext.Current.CancellationToken);

        await AssertNamesAsync(files.SolutionPath);
    }

    [Theory]
    [InlineData("ConditionalSolution")]
    [InlineData("MultiTargetSolution")]
    [InlineData("GeneratorSolution")]
    [InlineData("SelectionSolution")]
    public Task MapAsync_InAnotherKindOfSolution_PrintsTheSameNames(string fixture) =>
        AssertNamesAsync(Path.Combine(Fixtures.RepositoryRoot, "fixtures", fixture, fixture + ".slnx"));

    private static async Task AssertNamesAsync(string solutionPath)
    {
        using var registry = new WorkspaceRegistry(watch: false);

        await registry.LoadAsync(solutionPath, TestContext.Current.CancellationToken);

        using var lease = registry.Resolve(null, null).Value;
        var workspace = lease.Workspace;
        var hunks = await HunksAsync(workspace);
        var cold = await MappedAsync(workspace, [.. hunks]);

        foreach (var project in workspace.Solution.Projects)
            await project.GetCompilationAsync(TestContext.Current.CancellationToken);

        Assert.Equal(cold, await MappedAsync(workspace, [.. hunks]));
        Assert.Contains("  EXACT ", cold, StringComparison.Ordinal);

        foreach (Match named in Named().Matches(cold))
            await AssertNameAsync(workspace, named.Groups["name"].Value);
    }

    private static async Task AssertNameAsync(LoadedWorkspace workspace, string name)
    {
        var isId = SymbolReference.IsDocumentationId(name);
        var reference = isId && await SymbolLookup.ResolveAsync(workspace, name, TestContext.Current.CancellationToken) is { IsOk: true, Value: { } symbol } ? OutlineService.Reference(symbol, "short") : name;

        if (SymbolReference.IsDocumentationId(reference))
            return;

        Assert.Equal(!isId, await IsUniqueAsync(workspace, reference));
    }

    private static async Task<bool> IsUniqueAsync(LoadedWorkspace workspace, string name)
    {
        var query = SymbolReference.Parse(name) ?? throw new InvalidOperationException(name);
        var declared = await SymbolFinder.FindSourceDeclarationsAsync(workspace.Solution, SymbolReference.Searched(query), ignoreCase: false, TestContext.Current.CancellationToken);
        var matching = SymbolReference.Expanded(declared, query).Where(symbol => SymbolReference.Matches(symbol, query)).Select(static symbol => $"{symbol.ContainingAssembly?.Name}/{SymbolFormat.Location(symbol)}").Distinct();

        return declared.Count() <= 100 && matching.Count() is 1;
    }

    private static async Task<List<DiffHunk>> HunksAsync(LoadedWorkspace workspace)
    {
        List<DiffHunk> hunks = [];

        foreach (var document in workspace.Solution.Projects.SelectMany(static project => project.Documents).Where(static document => document.FilePath?.Contains("obj", StringComparison.Ordinal) is false).DistinctBy(static document => document.FilePath))
        {
            var lines = (await document.GetTextAsync(TestContext.Current.CancellationToken)).Lines.Count;

            hunks.AddRange(Enumerable.Range(1, lines).Select(line => new DiffHunk(PositionFormat.Relative(workspace.Root, document.FilePath ?? string.Empty), line, 1)));
        }

        return hunks;
    }

    private static async Task<string> MappedAsync(LoadedWorkspace workspace, IReadOnlyList<DiffHunk> hunks) =>
        (await DiffSymbolService.MapAsync(workspace, hunks, new DiffMapping(100_000), TestContext.Current.CancellationToken)).Value ?? string.Empty;

    [GeneratedRegex(@"  EXACT (?<name>[^\r\n]+)")]
    private static partial Regex Named();
}

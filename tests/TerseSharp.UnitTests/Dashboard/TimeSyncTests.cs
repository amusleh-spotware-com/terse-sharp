using System.Reflection;
using System.Text.RegularExpressions;
using ModelContextProtocol.Server;
using TerseSharp.Server;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

public sealed partial class TimeSyncTests
{
    private static readonly (string Reason, string[] Parameters)[] NotCounted =
    [
        ("git takes several paths in one command", ["changed_files.paths", "diff_symbols.paths", "diff_text.paths"]),
        ("dotnet format --include takes several files in one command", ["format.paths", "cleanup.paths"]),
        ("one dotnet build prints the diagnostics of every file", ["analyze.paths", "gate.paths"]),
        ("one Read of the file returns every range", ["read_text.ranges"]),
        ("one dotnet test --filter takes several tests", ["run_tests.tests"]),
        ("one Grep takes several expressions as a|b and several globs", ["search_text.queries", "search_text.paths", "search_regex.queries", "search_regex.paths", "search_symbols.queries", "find_usages.symbolIds"]),
        ("one Glob takes several names as {a,b}", ["find_files.globs"]),
        ("the types may share a file, and the answer does not say", ["get_type_outline.symbolIds"]),
        ("no built-in tool does this", ["xaml_validate.paths", "workspace_status.guards"]),
        ("rows that stand together move in one Edit", ["edit_text.rows"]),
        ("they filter the remembered failures, they are not targets", ["rerun_failed.tests", "rerun_failed.exclude"]),
        ("an option of one command", ["build.properties", "run_tests.properties", "run_tests.runSettings", "rerun_failed.properties", "list_tests.properties"]),
        ("part of the edit it comes with", ["replace_symbol_body.usings", "replace_symbol.usings", "replace_symbol.add", "replace_symbol.fix", "add_member.usings", "write_text.usings", "edit_text.usings"]),
        ("counted by the ids it is paired with, and members added to one type fit in one Edit", ["replace_symbol.declarations", "add_member.declarations"]),
    ];

    private static readonly string[] ReplaysCountedAsRuns = ["UnchangedRun.cs"];
    private static readonly string[] ReplaysOfAMomentThatAreNotCounted = ["ListingMemo.cs"];

    [Fact]
    public void EveryBatchParameter_IsCountedAsRoundTrips_OrListedHereWithAReason()
    {
        var named = RoundTrips.Named.ToHashSet();
        var batches = Declared().Where(static parameter => parameter.Type.IsArray).ToLookup(parameter => named.Contains((parameter.Tool, parameter.Name)), static parameter => parameter.Tool + "." + parameter.Name);

        Assert.True(batches[true].Count() >= 12);
        Assert.All(NotCounted, static entry => Assert.NotEmpty(entry.Reason));
        Assert.Equal(
            batches[false].Order(StringComparer.Ordinal),
            NotCounted.SelectMany(static entry => entry.Parameters).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EveryCountedBatch_NamesAParameterItsToolDeclares()
    {
        var declared = Declared().Select(static parameter => (parameter.Tool, parameter.Name)).ToHashSet();

        Assert.NotEmpty(RoundTrips.Named);
        Assert.All(RoundTrips.Named, batch => Assert.Contains(batch, declared));
    }

    [Fact]
    public async Task EveryReplayedAnswer_IsCountedAsARunNotRepeated_OrListedHere()
    {
        var sources = Directory.EnumerateFiles(Path.Combine(Fixtures.RepositoryRoot, "src", "TerseSharp.Server"), "*.cs", SearchOption.AllDirectories)
            .Where(static path => !path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal));
        var replaying = new List<string>();

        foreach (var path in sources)
        {
            if (Replay.IsMatch(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)))
                replaying.Add(Path.GetFileName(path));
        }

        Assert.Equal(ReplaysCountedAsRuns.Concat(ReplaysOfAMomentThatAreNotCounted).Order(StringComparer.Ordinal), replaying.Order(StringComparer.Ordinal));
    }

    private static IEnumerable<(string Tool, string Name, Type Type)> Declared() => typeof(ToolGroups).Assembly.GetTypes()
        .SelectMany(static type => type.GetMethods())
        .Select(static method => (Method: method, Tool: method.GetCustomAttribute<McpServerToolAttribute>()?.Name))
        .Where(static entry => entry.Tool is not null)
        .SelectMany(static entry => entry.Method.GetParameters().Select(parameter => (entry.Tool ?? string.Empty, parameter.Name ?? string.Empty, parameter.ParameterType)));

    [GeneratedRegex(@"UNCHANGED[^""\r\n]*since this exact call \{")]
    private static partial Regex Replay { get; }
}

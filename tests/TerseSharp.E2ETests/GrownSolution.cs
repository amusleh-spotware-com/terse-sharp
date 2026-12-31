using TerseSharp.Server.Reports;

namespace TerseSharp.E2ETests;

internal sealed record GrownStep(string Name, string Tool, double Growth, Dictionary<string, object?> Arguments);

internal readonly record struct Cost(double Milliseconds, long Kilobytes);

internal sealed class GrownSolution(int projects, int filesPerProject) : IAsyncDisposable
{
    private const int Rounds = 8;
    private const string Settings = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework><Nullable>enable</Nullable></PropertyGroup>";

    private readonly string root = Directory.CreateTempSubdirectory("terse-e2e-grown-").FullName;
    private readonly string home = Directory.CreateTempSubdirectory("terse-e2e-home-").FullName;

    public async Task<IReadOnlyDictionary<string, Cost>> MeasureAsync(IReadOnlyList<GrownStep> steps, CancellationToken cancellationToken)
    {
        await WriteAsync(cancellationToken);

        var server = await TerseServerProcess.StartAsync(
            root,
            [TerseServerFixture.ServerAssemblyPath(), "serve", "--tools", "all", "--workspace", Path.Combine(root, "Grown.slnx")],
            new Dictionary<string, string>(StringComparer.Ordinal) { ["TERSE_HOME"] = home },
            cancellationToken);

        try
        {
            foreach (var step in steps)
                await RepeatAsync(server, step, cancellationToken);
        }
        finally
        {
            await server.StopAsync();
        }

        return Costs(steps, await CallLog.ReadAsync(home, DateTimeOffset.MinValue, cancellationToken));
    }

    public ValueTask DisposeAsync()
    {
        TerseTempSolution.Delete(root);
        TerseTempSolution.Delete(home);

        return ValueTask.CompletedTask;
    }

    private static async Task RepeatAsync(TerseServerProcess server, GrownStep step, CancellationToken cancellationToken)
    {
        for (var round = 0; round < Rounds; round++)
        {
            var answer = await server.CallAsync(step.Tool, step.Arguments, cancellationToken);

            Assert.False(answer.StartsWith("ERROR", StringComparison.Ordinal), step.Name + ": " + answer);
        }
    }

    private static Dictionary<string, Cost> Costs(IReadOnlyList<GrownStep> steps, IReadOnlyList<LoggedCall> calls)
    {
        Assert.Equal(steps.Count * Rounds, calls.Count);

        return calls.OrderBy(static call => call.At).Chunk(Rounds).Zip(steps).ToDictionary(
            static pair => pair.Second.Name,
            static pair => new Cost(pair.First.Min(static call => call.Exact), pair.First.Select(static call => call.AllocatedKb).Order().ElementAt(Rounds / 2)),
            StringComparer.Ordinal);
    }

    private async Task WriteAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.Combine(root, ".git"));

        for (var project = 0; project < projects; project++)
            await WriteProjectAsync(project, cancellationToken);

        var listed = string.Concat(Enumerable.Range(0, projects).Select(static project => $"<Project Path=\"Part{project}/Part{project}.csproj\" />"));

        await File.WriteAllTextAsync(Path.Combine(root, "Grown.slnx"), "<Solution>" + listed + "</Solution>", cancellationToken);
    }

    private async Task WriteProjectAsync(int project, CancellationToken cancellationToken)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, $"Part{project}")).FullName;
        var reference = project > 0 ? "<ItemGroup><ProjectReference Include=\"../Part0/Part0.csproj\" /></ItemGroup>" : string.Empty;

        await File.WriteAllTextAsync(Path.Combine(folder, $"Part{project}.csproj"), Settings + reference + "</Project>", cancellationToken);

        await File.WriteAllTextAsync(Path.Combine(folder, "Assembly.cs"), "[assembly: System.CLSCompliant(true)]\n", cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folder, "Split.cs"), $"namespace Part{project};\n\npublic partial class Split{project}\n{{\n    public int Kept {{ get; }} = 3;\n\n    public int Total(int count)\n    {{\n        return count;\n    }}\n}}\n", cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folder, "Split.Made.cs"), $"namespace Part{project};\n\npublic partial class Split{project}\n{{\n    public Split{project}() {{ }}\n}}\n", cancellationToken);

        for (var file = 0; file < filesPerProject; file++)
            await File.WriteAllTextAsync(Path.Combine(folder, $"Item{file}.cs"), Source(project, file), cancellationToken);
    }

    private static string Source(int project, int file) => $$"""
        namespace Part{{project}};

        public sealed class Item{{project}}x{{file}}
        {
            private readonly int seed = {{file}};

            public int Total(int count)
            {
                var total = seed;

                for (var index = 0; index < count; index++)
                    total += Weighed(index);

                return total;
            }

            private static int Weighed(int index) => index * {{file + 1}};
        }
        """;
}

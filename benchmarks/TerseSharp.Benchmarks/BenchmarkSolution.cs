namespace TerseSharp.Benchmarks;

internal static class BenchmarkSolution
{
    private const int Projects = 20;
    private const int Files = 100;

    public static async Task<string> PathAsync(CancellationToken cancellationToken)
    {
        var root = Path.Combine(Path.GetTempPath(), string.Create(CultureInfo.InvariantCulture, $"terse-bench-{Projects}x{Files}"));
        var solution = Path.Combine(root, "Bench.slnx");

        if (File.Exists(solution))
            return solution;

        for (var project = 0; project < Projects; project++)
            await ProjectAsync(root, project, cancellationToken).ConfigureAwait(false);

        await File.WriteAllTextAsync(solution, "<Solution>\n" + string.Concat(Enumerable.Range(0, Projects).Select(static project => $"  <Project Path=\"src/Part{project}/Part{project}.csproj\" />\n")) + "</Solution>\n", cancellationToken).ConfigureAwait(false);

        return solution;
    }

    private static async Task ProjectAsync(string root, int project, CancellationToken cancellationToken)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "src", $"Part{project}")).FullName;
        var reference = project > 0 ? $"<ItemGroup><ProjectReference Include=\"../Part{project - 1}/Part{project - 1}.csproj\" /></ItemGroup>" : string.Empty;

        await File.WriteAllTextAsync(Path.Combine(folder, $"Part{project}.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable></PropertyGroup>" + reference + "</Project>", cancellationToken).ConfigureAwait(false);

        for (var file = 0; file < Files; file++)
            await File.WriteAllTextAsync(Path.Combine(folder, $"Order{file}Service.cs"), Source(project, file), cancellationToken).ConfigureAwait(false);
    }

    private static string Source(int project, int file)
    {
        var parent = project > 0 ? $"Part{project - 1}.Order{file}Service.Total(count)" : "count";

        return $$"""
            using System.Collections.Generic;
            using System.Linq;

            namespace Part{{project}};

            public interface IOrder{{file}}Service
            {
                int Submit(IReadOnlyList<int> orders);
            }

            public sealed class Order{{file}}Service : IOrder{{file}}Service
            {
                private readonly Dictionary<string, int> _known = new();

                public static int Total(int count) => {{parent}} + {{file}};

                public int Submit(IReadOnlyList<int> orders)
                {
                    var submitted = 0;

                    foreach (var order in orders.Where(static order => order > {{file}}))
                        submitted += Accept(order);

                    return submitted;
                }

                private int Accept(int order)
                {
                    var name = "order-" + order;

                    if (_known.TryGetValue(name, out var seen))
                        return seen;

                    _known[name] = Total(order);

                    return _known[name];
                }
            }
            """;
    }
}

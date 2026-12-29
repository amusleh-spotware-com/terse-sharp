namespace TerseSharp.E2ETests;

internal static class RoutingTrees
{
    public static async Task WriteAsync(string root, CancellationToken cancellationToken)
    {
        foreach (var tree in new[] { "home", "other" })
        {
            Directory.CreateDirectory(Path.Combine(root, tree, ".git"));
            await SolutionAsync(Path.Combine(root, tree, "Demo.slnx"), "Demo", cancellationToken);
        }

        await SolutionAsync(Path.Combine(root, "home", "nested", "Nested.slnx"), "Extra", cancellationToken);
        await SolutionAsync(Path.Combine(root, "P1", "P1.slnx"), "P1Lib", cancellationToken);
        await SolutionAsync(Path.Combine(root, "P2", "P2.slnx"), "P2Lib", cancellationToken);
    }

    private static async Task SolutionAsync(string solution, string project, CancellationToken cancellationToken)
    {
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(solution)!, project)).FullName;

        await File.WriteAllTextAsync(solution, "<Solution>\n  <Project Path=\"" + project + "/" + project + ".csproj\" />\n</Solution>\n", cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(directory, project + ".csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>", cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(directory, "Class1.cs"), "namespace " + project + ";\n\npublic sealed class Class1\n{\n    public int Run() => 1;\n}\n", cancellationToken);
    }
}

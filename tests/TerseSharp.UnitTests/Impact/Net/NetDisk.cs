using TerseSharp.Core;

namespace TerseSharp.UnitTests.Impact.Net;

internal sealed class NetDisk : IDisposable
{
    private const string Generated = "namespace App { public class Made : Lib.Mold { } public partial class Half : Lib.Mold { } }\n";
    private const string GeneratedHere = "namespace Lib { public partial class OwnHalf : OwnMold { } }\n";

    private static readonly string[] Projects = ["Lib", "Mid", "App", "Friend", "Tool"];

    private readonly string root = Directory.CreateTempSubdirectory("terse-net-").FullName;
    private readonly WorkspaceRegistry registry = new(watch: false);
    private WorkspaceLease lease;

    public LoadedWorkspace Workspace => lease.Workspace;

    public static async Task<NetDisk> OpenAsync(CancellationToken cancellationToken)
    {
        var disk = new NetDisk();

        await disk.WriteAsync(cancellationToken);
        await disk.registry.LoadAsync(Path.Combine(disk.root, "Net.slnx"), cancellationToken);
        disk.lease = disk.registry.Resolve(null, null).Value;

        return disk;
    }

    public string PathOf(string path) => Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));

    public void Dispose()
    {
        lease.Dispose();
        registry.Dispose();
        Directory.Delete(root, recursive: true);
    }

    private async Task WriteAsync(CancellationToken cancellationToken)
    {
        await SaveAsync("Net.slnx", "<Solution>" + string.Concat(Projects.Select(static name => "<Project Path=\"" + name + "/" + name + ".csproj\" />")) + "</Solution>\n", cancellationToken);
        await SaveAsync(TerseConfigFile.FileName, "{\"policy\":{\"enabled\":false}}\n", cancellationToken);
        await SaveAsync("Lib/Lib.csproj", Project("nullable;CS0649;CS0169"), cancellationToken);
        await SaveAsync("Mid/Mid.csproj", Project("nullable", "Lib"), cancellationToken);
        await SaveAsync("App/App.csproj", Project("nullable;CS8509;CS0108;CS0618;CS0219", "Lib", "Mid"), cancellationToken);
        await SaveAsync("Friend/Friend.csproj", Project("nullable", "Lib"), cancellationToken);
        await SaveAsync("Tool/Tool.csproj", Project("nullable", "Lib").Replace("<PropertyGroup>", "<PropertyGroup><OutputType>Exe</OutputType>", StringComparison.Ordinal), cancellationToken);
        await SaveAsync("App/Made.cs", Generated, cancellationToken);
        await SaveAsync("Lib/OwnMade.cs", GeneratedHere, cancellationToken);

        foreach (var file in NetSource.Files().Where(static file => Array.Exists(Projects, name => file.Path.StartsWith(name + "/", StringComparison.Ordinal))).Concat(Projects.SelectMany(NetSolution.Filled)))
            await SaveAsync(file.Path, file.Text, cancellationToken);
    }

    private async Task SaveAsync(string path, string text, CancellationToken cancellationToken)
    {
        var full = PathOf(path);

        Directory.CreateDirectory(Path.GetDirectoryName(full) ?? root);
        await File.WriteAllTextAsync(full, text, cancellationToken);
    }

    private static string Project(string errors, params string[] references) =>
        "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework><Nullable>enable</Nullable><LangVersion>preview</LangVersion><WarningsAsErrors>" + errors + "</WarningsAsErrors></PropertyGroup><ItemGroup>"
        + string.Concat(references.Select(static reference => "<ProjectReference Include=\"../" + reference + "/" + reference + ".csproj\" />"))
        + "</ItemGroup></Project>\n";
}

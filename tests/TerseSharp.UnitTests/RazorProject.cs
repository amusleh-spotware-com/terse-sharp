using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

internal sealed class RazorProject : IDisposable
{
    public const string Loaded = "<p>loaded</p>\n";
    public const string Outside = "<p>saved outside</p>\n";

    private readonly string root = PathBoundary.RealPath(Directory.CreateTempSubdirectory("terse-razor-project-").FullName);
    private readonly WorkspaceRegistry registry = new(watch: false);

    public string Page => PathOf("Page.razor");

    public string Code => PathOf("Code.cs");

    public LoadedWorkspace Workspace => registry.All()[0];

    public static Task<RazorProject> OpenAsync(CancellationToken cancellationToken) => OpenAsync(string.Empty, cancellationToken);

    public static async Task<RazorProject> OpenAsync(string settings, CancellationToken cancellationToken)
    {
        var project = new RazorProject();
        var file = project.PathOf("Probe.csproj");

        await File.WriteAllTextAsync(file, "<Project Sdk=\"Microsoft.NET.Sdk.Razor\"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup>" + settings + "</Project>", cancellationToken);
        await File.WriteAllTextAsync(project.Page, Loaded, cancellationToken);
        await File.WriteAllTextAsync(project.Code, "namespace Probe;\n\npublic sealed class Code;\n", cancellationToken);
        await project.registry.LoadAsync(file, cancellationToken);

        return project;
    }

    public string PathOf(string relative) => Path.Combine(root, relative);

    public async Task<bool> SavedOutsideAsync(string path, string text, CancellationToken cancellationToken)
    {
        await File.WriteAllTextAsync(path, text, cancellationToken);
        Workspace.Sync.Notice(path);

        return await Workspace.Sync.SyncAsync(Workspace, null, cancellationToken);
    }

    public async Task<SourceText> HeldAsync(string path, CancellationToken cancellationToken) => await Workspace.Solution.Projects
        .SelectMany(static project => project.AdditionalDocuments)
        .Single(document => PathBoundary.SameFile(document.FilePath, path))
        .GetTextAsync(cancellationToken);

    public void Dispose()
    {
        registry.Dispose();
        Directory.Delete(root, recursive: true);
    }
}

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.UnitTests.Impact.Net;

internal static class NetSolution
{
    public const int Fillers = 20;
    public static readonly string Root = Path.Combine(AppContext.BaseDirectory, "net");

    private const string Pressed = "namespace App { public class Made : Lib.Mold { } public partial class Half : Lib.Mold { } }";
    private const string PressedHere = "namespace Lib { public partial class OwnHalf : OwnMold { } }";

    private static readonly ImmutableArray<MetadataReference> Framework =
    [
        .. new[] { "System.Private.CoreLib", "System.Runtime", "System.Collections", "System.Linq" }
            .Select(static name => MetadataReference.CreateFromFile(System.Reflection.Assembly.Load(name).Location)),
    ];

    private static readonly NetProject[] Projects =
    [
        new("Lib", "Lib", [], ["CS0649", "CS0169", "CS0414", "CS8618"]) { Generated = PressedHere },
        new("Mid", "Mid", ["Lib"], []),
        new("App", "App", ["Lib", "Mid"], ["CS8509", "CS0108", "CS0618", "CS8602", "CS8625", "CS0219"]) { Generated = Pressed },
        new("Friend", "Friend", ["Lib"], []),
        new("Tool", "Tool", ["Lib"], []) { Kind = OutputKind.ConsoleApplication },
        new("Multi(old)", "Multi", [], []),
        new("Multi(new)", "Multi", [], []) { Symbols = ["FRESH"] },
        new("MultiApp", "MultiApp", ["Multi(new)"], []),
    ];

    public static Solution Create(AdhocWorkspace workspace)
    {
        var solution = workspace.CurrentSolution;
        var files = NetSource.Files().ToLookup(static file => file.Path[..file.Path.IndexOf('/', StringComparison.Ordinal)], StringComparer.Ordinal);
        var ids = Projects.ToDictionary(static project => project.Name, static project => ProjectId.CreateNewId(project.Name), StringComparer.Ordinal);

        foreach (var project in Projects)
        {
            solution = solution.AddProject(project.Info(ids[project.Name], Framework, project.References.Select(name => ids[name])));

            foreach (var (path, text) in files[project.Folder].Concat(Filled(project.Folder)))
                solution = solution.AddDocument(DocumentId.CreateNewId(ids[project.Name], path), Path.GetFileName(path), SourceText.From(text), filePath: PathOf(path));
        }

        return solution;
    }

    public static string PathOf(string path) => Path.Combine(Root, path.Replace('/', Path.DirectorySeparatorChar));

    public static IEnumerable<(string Path, string Text)> Filled(string folder) => Enumerable
        .Range(0, Fillers)
        .Select(number => (
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{folder}/Fill/Fill{number:00}.cs"),
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"namespace {folder}.Fill;\ninternal static class Fill{number:00} {{ public static int N{number:00} => {number}; }}\n")));

    private sealed record NetProject(string Name, string Folder, string[] References, string[] Errors)
    {
        public string? Generated { get; init; }

        public OutputKind Kind { get; init; } = OutputKind.DynamicallyLinkedLibrary;

        public string[] Symbols { get; init; } = [];

        public ProjectInfo Info(ProjectId id, ImmutableArray<MetadataReference> framework, IEnumerable<ProjectId> references) => ProjectInfo.Create(
            id,
            VersionStamp.Default,
            Name,
            Folder,
            LanguageNames.CSharp,
            filePath: PathOf(Folder + "/" + Folder + ".csproj"),
            compilationOptions: new CSharpCompilationOptions(Kind, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable)
                .WithSpecificDiagnosticOptions(Errors.Select(static error => KeyValuePair.Create(error, ReportDiagnostic.Error))),
            parseOptions: new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols: Symbols),
            projectReferences: references.Select(static reference => new ProjectReference(reference)),
            metadataReferences: framework,
            analyzerReferences: Generated is { } source ? [new GeneratorReference(new NetGenerator(source).AsSourceGenerator())] : []);
    }
}

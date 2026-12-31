using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;
using TerseSharp.UnitTests.Impact;

namespace TerseSharp.UnitTests;

public sealed class WholeCompilationTests
{
    private const string Runs = "internal static class Runs { private static void Main() { } }";

    private static readonly CSharpParseOptions Parsed = new(LanguageVersion.Preview, DocumentationMode.Diagnose);

    private static readonly MetadataReference[] References =
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Where(static path => Path.GetFileName(path).StartsWith("System.", StringComparison.Ordinal)).Select(static path => MetadataReference.CreateFromFile(path))];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("CS0017", OutputKind.ConsoleApplication, null, Runs, "internal static class Other { private static void Main() { } }")]
    [InlineData("CS4009", OutputKind.ConsoleApplication, null, "internal static class Late { private static async void Main() => await System.Threading.Tasks.Task.Yield(); }", "")]
    [InlineData("CS8805", OutputKind.DynamicallyLinkedLibrary, null, "System.Console.WriteLine(1);", "")]
    [InlineData("CS7022", OutputKind.ConsoleApplication, null, "System.Console.WriteLine(1);", Runs)]
    [InlineData("CS0028", OutputKind.ConsoleApplication, null, Runs, "internal static class Wrong { private static void Main(int count) { } }")]
    [InlineData("CS0402", OutputKind.ConsoleApplication, null, Runs, "internal static class Wrong<T> { private static void Main() { } }")]
    [InlineData("CS8892", OutputKind.ConsoleApplication, null, Runs, "internal static class Late { private static async System.Threading.Tasks.Task Main() => await System.Threading.Tasks.Task.Yield(); }")]
    [InlineData("CS8899", OutputKind.ConsoleApplication, null, "internal static class Native { [System.Runtime.InteropServices.UnmanagedCallersOnly] private static void Main() { } }", "")]
    [InlineData("CS1556", OutputKind.ConsoleApplication, "Kinds", "internal enum Kinds { }", "")]
    [InlineData("CS1558", OutputKind.ConsoleApplication, "Idle", "internal static class Idle { }", Runs)]
    [InlineData("CS8625", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split { public string Name = null; }", "public partial class Split { public Split() { } }")]
    [InlineData("CS8600", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split { public System.Func<int> Name { get; } = () => { string text = null; return 1; }; }", "public partial class Split { public Split() { } }")]
    [InlineData("CS8602", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split { public static int Name = Of()!.Length + Of().Length; private static string? Of() => null; }", "public partial class Split { static Split() { } }")]
    [InlineData("CS1717", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split { public System.Action Name { get; } = () => { var at = 1; at = at; }; }", "public partial class Split { public Split() { } }")]
    [InlineData("CS8625", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split { public string Name = null; public partial Split(); }", "public partial class Split { public partial Split() { } }")]
    [InlineData("CS8625", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split { public partial Split(); }", "public partial class Split { public string Name = null; public partial Split() { } }")]
    [InlineData("CS8602", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split(string? text) { public int Length() => text.Length; }", "public partial class Split { public int Name = 1; }")]
    [InlineData("CS8625", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split : Based { public string Name = Named(null); public static string Named(string text) => text; }", "public partial class Split(string name) : Based { } public class Based { }")]
    [InlineData("CS8618", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split { public string Name { get; set; } }", "public partial class Split { public int Count { get; set; } }")]
    [InlineData("CS8618", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split { public Split() { } }", "public partial class Split { public string Name { get; set; } }")]
    [InlineData("CS8618", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split(int at) { public int At => at; }", "public partial class Split { public string Name { get; set; } }")]
    [InlineData("CS8618", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split(int at) { public int At => at; }", "public partial class Split { public string Name; public void Set() => Name = \"a\"; }")]
    [InlineData("CS8618", OutputKind.DynamicallyLinkedLibrary, null, "public partial record Split(int At);", "public partial record Split { public string Name { get; set; } }")]
    [InlineData("CS8618", OutputKind.DynamicallyLinkedLibrary, null, "public partial record struct Split(int At);", "public partial record struct Split { public string Name { get; set; } }")]
    [InlineData("CS9264", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split(int at) { public int At => at; }", "public partial class Split { public string Name { get => field; set; } }")]
    [InlineData("CS3005", OutputKind.DynamicallyLinkedLibrary, null, "[assembly: System.CLSCompliant(true)] public class Order { }", "public class order { }")]
    [InlineData("CS3005", OutputKind.DynamicallyLinkedLibrary, null, "[assembly: System.CLSCompliant(true)] public partial class Order { public void Go() { } }", "public partial class Order { public void go() { } }")]
    [InlineData("CS9265", OutputKind.DynamicallyLinkedLibrary, null, "internal ref struct Held { internal ref int Kept; internal void Set() => Kept = 3; }", "")]
    [InlineData("CS0169", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split { private int unused; }", "public partial class Split { }")]
    [InlineData("CS0649", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split { private int unset; }", "public partial class Split { public int Get() => unset; }")]
    [InlineData("CS1571", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split { /** <param name=\"at\">x</param><param name=\"at\">y</param> */ public partial void Go(int at); }", "public partial class Split { /** <param name=\"at\">x</param> */ public partial void Go(int at) { } }")]
    [InlineData("CS1591", OutputKind.DynamicallyLinkedLibrary, null, "public partial class Split { }", "public partial class Split { public void Go() { } }")]
    [InlineData("CS1571", OutputKind.DynamicallyLinkedLibrary, null, "public static partial class Split { /** <param name=\"at\">x</param><param name=\"at\">y</param> */ extension(int at) { public int One => 1; } }", "public static partial class Split { /** <param name=\"at\">x</param> */ extension(int at) { public int Two => 2; } }")]
    public async Task Reported_ForEachFileAlone_AnswersWhatAWholeCompilationReportsThere(string id, OutputKind kind, string? mainType, string first, string second)
    {
        var project = Project(new CSharpCompilationOptions(kind, mainTypeName: mainType, warningLevel: 9999, nullableContextOptions: NullableContextOptions.Enable), Parsed, [first, second]);

        Assert.Contains(id, await ComparedAsync(project));
    }

    [Theory]
    [InlineData("[assembly: System.CLSCompliant(false)] [System.CLSCompliant(true)] public partial class Order { public void Go() { } }", "public partial class Order { public void go() { } } public class order { }")]
    [InlineData("[System.CLSCompliant(true)] public partial class Order { public void Go() { } }", "public partial class Order { public void go() { } } public class order { }")]
    public async Task Reported_WhereTheAssemblyIsNotCompliant_HoldsNoNameThatDiffersOnlyInCase(string first, string second) =>
        Assert.DoesNotContain("CS3005", await ComparedAsync(Project(new(OutputKind.DynamicallyLinkedLibrary, warningLevel: 9999), Parsed, [first, second])));

    [Fact]
    public async Task Reported_ForAFileParsedWithABrokenSymbol_AnswersTheErrorOfTheOptions()
    {
        var project = Project(new(OutputKind.DynamicallyLinkedLibrary), Parsed.WithPreprocessorSymbols("not a symbol"), ["public class Sample { }"]);

        Assert.Contains("CS8301", await ComparedAsync(project));
    }

    [Fact]
    public async Task Reported_ForTwoInterceptorsOfOneCall_NamesBoth()
    {
        const string Calls = "namespace Shop; public static class Calls { public static void Go() { } public static void Run() => Go(); }";
        const string Attribute = "namespace System.Runtime.CompilerServices { [System.AttributeUsage(System.AttributeTargets.Method, AllowMultiple = true)] internal sealed class InterceptsLocationAttribute(int version, string data) : System.Attribute { } }";
        var parsed = Parsed.WithFeatures([new("InterceptorsNamespaces", "Shop")]);
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);
        var data = await InterceptedAsync(Project(options, parsed, [Calls]));
        var marked = $"namespace Shop {{ internal static class NAME {{ [System.Runtime.CompilerServices.InterceptsLocation({data})] internal static void Taken() {{ }} }} }}";
        var project = Project(options, parsed, [Calls, marked.Replace("NAME", "First", StringComparison.Ordinal), marked.Replace("NAME", "Second", StringComparison.Ordinal), Attribute]);

        Assert.Contains("CS9153", await ComparedAsync(project));
    }

    [Theory]
    [InlineData("internal class Made { private int unused; }", "CS0169", false)]
    [InlineData("internal class Made { private int unused; }", "CS0169", true)]
    [InlineData("internal static class Made { private static void Main(int count) { } }", "CS0028", false)]
    [InlineData("internal class Made { public string Name = null; }", "CS8625", false)]
    public async Task Reported_ForAFileAGeneratorMade_AnswersWhatAWholeCompilationReportsThere(string text, string id, bool isBesideAnother)
    {
        var options = new CSharpCompilationOptions(OutputKind.ConsoleApplication, nullableContextOptions: NullableContextOptions.Enable);
        var project = Project(options, Parsed, [Runs, "internal class Plain { }"]).AddAnalyzerReference(new GeneratorReference(new TextGenerator("#nullable enable\n" + text).AsSourceGenerator()));
        var made = Assert.Single(await project.GetSourceGeneratedDocumentsAsync(Token));
        string[] files = isBesideAnother ? [Path.GetFullPath(made.FilePath!), project.Documents.Last().FilePath!] : [Path.GetFullPath(made.FilePath!)];

        var scope = await FileScope.OfAsync(project, await CompilationAsync(project), files.ToHashSet(StringComparer.OrdinalIgnoreCase), Token);

        Assert.Contains(Within(made, SuppressedDiagnostics.Reported(scope, Token)), line => line.StartsWith(id, StringComparison.Ordinal));
    }

    [Fact]
    public async Task OfAsync_ForAFileNoDocumentHolds_JudgesTheWholeProject()
    {
        var written = Project(new(OutputKind.DynamicallyLinkedLibrary), Parsed, [Runs]);
        var path = Path.ChangeExtension(written.Documents.First().FilePath!, ".razor");
        var project = written.AddAdditionalDocument("0.razor", "<p></p>", filePath: path).Project;

        var scope = await FileScope.OfAsync(project, await CompilationAsync(project), new HashSet<string>(StringComparer.OrdinalIgnoreCase) { path }, Token);

        Assert.True(scope.IsWhole);
    }

    private static async Task<string> InterceptedAsync(Project project)
    {
        var compilation = await CompilationAsync(project);
        var tree = compilation.SyntaxTrees.First();
        var call = (await tree.GetRootAsync(Token)).DescendantNodes().OfType<InvocationExpressionSyntax>().First();
        var location = compilation.GetSemanticModel(tree).GetInterceptableLocation(call, Token) ?? throw new InvalidOperationException("the call has no interceptable location");

        return location.Version.ToString(CultureInfo.InvariantCulture) + ", \"" + location.Data + "\"";
    }

    private static async Task<IReadOnlySet<string>> ComparedAsync(Project project)
    {
        var whole = SuppressedDiagnostics.Reported(FileScope.Whole(project, (await CompilationAsync(project)).Clone()), Token);

        foreach (var document in project.Documents)
        {
            var scope = await FileScope.OfAsync(project, (await CompilationAsync(project)).Clone(), new HashSet<string>(StringComparer.OrdinalIgnoreCase) { document.FilePath! }, Token);

            Assert.False(scope.IsWhole);
            Assert.Equal(Within(document, whole), Within(document, SuppressedDiagnostics.Reported(scope, Token)));
        }

        return whole.Where(static diagnostic => diagnostic.Location.IsInSource).Select(static diagnostic => diagnostic.Id).ToHashSet(StringComparer.Ordinal);
    }

    private static string[] Within(Document document, ImmutableArray<Diagnostic> found) =>
        [.. found.Where(diagnostic => string.Equals(diagnostic.Location.SourceTree?.FilePath, document.FilePath, StringComparison.Ordinal)).Select(Described).Order(StringComparer.Ordinal)];

    private static string Described(Diagnostic diagnostic) =>
        diagnostic.Id + " " + diagnostic.Severity + " " + diagnostic.Location.GetLineSpan() + " " + diagnostic.GetMessage(CultureInfo.InvariantCulture);

    private static async Task<Compilation> CompilationAsync(Project project) =>
        await project.GetCompilationAsync(Token) ?? throw new InvalidOperationException(project.Name + " has no compilation");

    private static Project Project(CSharpCompilationOptions options, CSharpParseOptions parsed, ReadOnlySpan<string> texts)
    {
        var id = ProjectId.CreateNewId();
        List<DocumentInfo> documents = [with(texts.Length)];

        foreach (var text in texts)
            documents.Add(Document(id, documents.Count.ToString(CultureInfo.InvariantCulture) + ".cs", text));

        return new AdhocWorkspace()
            .AddProject(ProjectInfo.Create(id, VersionStamp.Create(), "Whole", "Whole", LanguageNames.CSharp, compilationOptions: options, parseOptions: parsed, documents: documents, metadataReferences: References));
    }

    private static DocumentInfo Document(ProjectId project, string name, string text) => DocumentInfo.Create(
        DocumentId.CreateNewId(project),
        name,
        loader: TextLoader.From(TextAndVersion.Create(SourceText.From(text), VersionStamp.Create())),
        filePath: Path.Combine(Path.GetTempPath(), "terse-whole", name));
}

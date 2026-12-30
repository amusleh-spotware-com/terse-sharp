using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class DerivationScopeTests
{
    private const string Low = """
        namespace Low;
        public interface IShape { void Draw(); }
        public interface IBox<T>;
        public abstract class Shape { public abstract void Fill(); public class Nested; }
        """;

    private static readonly MetadataReference Runtime = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Low.IShape", null, "public sealed class Circle : Low.IShape { public void Draw() { } }")]
    [InlineData("Low.IShape", "Draw", "public sealed class Circle : Low.IShape { public void Draw() { } }")]
    [InlineData("Low.Shape", "Fill", "public sealed class Solid : Low.Shape { public override void Fill() { } }")]
    [InlineData("Low.IBox`1", null, "public sealed class Crate : Low.IBox<int>;")]
    [InlineData("Low.Shape+Nested", null, "public sealed class Inner : Low.Shape.Nested;")]
    [InlineData("Low.IShape", null, "using Alias = Low.IShape; public sealed class Circle : Alias { public void Draw() { } }")]
    [InlineData("Low.IShape", null, "global using Alias = Low.IShape;|public sealed class Circle : Alias { public void Draw() { } }")]
    [InlineData("Low.IShape", null, "public partial class Circle { public void Draw() { } }|public partial class Circle : Low.IShape;")]
    public async Task ProjectsAsync_ForEveryWayABaseCanBeNamed_KeepsTheDerivingProjectAndTheFullAnswer(string type, string? member, string near)
    {
        using var workspace = new AdhocWorkspace();
        var index = new DocumentIndex();
        using var words = new SourceWordIndex();
        var solution = Build(workspace, ("Low", Low, ""), ("Near", near, "Low"), ("Far", "public sealed class Unrelated;", "Low"));
        var symbol = await SymbolAsync(solution, type, member);

        var scope = await DerivationScope.ProjectsAsync(index, await words.OfAsync(solution, Token), solution, symbol, Token);

        Assert.NotNull(scope);
        Assert.Contains(scope, static project => project.Name is "Near");
        Assert.DoesNotContain(scope, static project => project.Name is "Far");

        var narrowed = await SymbolDerivation.FindAsync(solution, symbol, Token, scope);

        Assert.False(solution.Projects.Single(static project => project.Name is "Far").TryGetCompilation(out _));
        Assert.Equal(Ids(await SymbolDerivation.FindAsync(solution, symbol, Token)), Ids(narrowed));
    }

    [Fact]
    public async Task ProjectsAsync_ThroughAnIntermediateInterfaceOfAnotherProject_FollowsTheChain()
    {
        using var workspace = new AdhocWorkspace();
        var index = new DocumentIndex();
        using var words = new SourceWordIndex();
        var solution = Build(
            workspace,
            ("Low", Low, ""),
            ("Middle", "public interface IMiddle : Low.IShape;", "Low"),
            ("Near", "public sealed class Circle : IMiddle { public void Draw() { } }", "Low,Middle"),
            ("Far", "public sealed class Unrelated;", "Low"));
        var symbol = await SymbolAsync(solution, "Low.IShape", null);

        var scope = await DerivationScope.ProjectsAsync(index, await words.OfAsync(solution, Token), solution, symbol, Token);

        Assert.NotNull(scope);
        Assert.Equal(["Middle", "Near"], scope.Select(static project => project.Name).Order(StringComparer.Ordinal));
        Assert.Contains("T:Circle", Ids(await SymbolDerivation.FindAsync(solution, symbol, Token, scope)));
    }

    [Fact]
    public async Task ProjectsAsync_WhenAGeneratorDeclaresTheIntermediateType_FindsTheHandWrittenTypeBelowIt()
    {
        using var workspace = new AdhocWorkspace();
        var index = new DocumentIndex();
        using var words = new SourceWordIndex();
        var solution = Build(
            workspace,
            ("Low", Low, ""),
            ("Generating", "public sealed class Host;", "Low"),
            ("Near", "public sealed class Circle : IGenerated { public void Draw() { } }", "Low,Generating"),
            ("Far", "public sealed class Unrelated;", "Low"));
        solution = solution.AddAnalyzerReference(solution.Projects.Single(static project => project.Name is "Generating").Id, new GeneratorReference());

        var scope = await DerivationScope.ProjectsAsync(index, await words.OfAsync(solution, Token), solution, await SymbolAsync(solution, "Low.IShape", null), Token);

        Assert.NotNull(scope);
        Assert.Equal(["Generating", "Near"], scope.Select(static project => project.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ProjectsAsync_ForAMetadataTypeOrAMemberNothingCanOverride_LeavesTheSearchWhole()
    {
        using var workspace = new AdhocWorkspace();
        var index = new DocumentIndex();
        using var words = new SourceWordIndex();
        var solution = Build(workspace, ("Low", "public sealed class Plain { public void Run() { } }", ""), ("Far", "public sealed class Unrelated;", "Low"));

        Assert.Null(await DerivationScope.ProjectsAsync(index, await words.OfAsync(solution, Token), solution, await SymbolAsync(solution, "System.IDisposable", null), Token));
        Assert.Null(await DerivationScope.ProjectsAsync(index, await words.OfAsync(solution, Token), solution, await SymbolAsync(solution, "Plain", "Run"), Token));
    }

    private static Solution Build(AdhocWorkspace workspace, params (string Name, string Files, string References)[] projects)
    {
        var solution = workspace.CurrentSolution;

        foreach (var (name, files, references) in projects)
        {
            var id = ProjectId.CreateNewId(name);
            var referenced = references.Split(',');
            ProjectReference[] known = [.. solution.Projects.Where(project => referenced.Contains(project.Name)).Select(static project => new ProjectReference(project.Id))];

            solution = solution
                .AddProject(id, name, name, LanguageNames.CSharp)
                .WithProjectCompilationOptions(id, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
                .AddMetadataReference(id, Runtime)
                .AddProjectReferences(id, known);

            foreach (var (number, text) in files.Split('|').Index())
                solution = solution.AddDocument(DocumentId.CreateNewId(id), string.Create(CultureInfo.InvariantCulture, $"{name}{number}.cs"), text);
        }

        return solution;
    }

    private static async Task<ISymbol> SymbolAsync(Solution solution, string type, string? member)
    {
        var compilation = await solution.Projects.Single(static project => project.Name is "Low").GetCompilationAsync(Token);
        var declared = compilation?.GetTypeByMetadataName(type);

        Assert.NotNull(declared);

        return member is null ? declared : declared.GetMembers(member).Single();
    }

    private static string[] Ids(ISymbol[] symbols) => [.. symbols.Select(static symbol => SymbolId.From(symbol).Value).Order(StringComparer.Ordinal)];

    private sealed class GeneratedContract : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context) =>
            context.RegisterPostInitializationOutput(static output => output.AddSource("Generated.g.cs", "public interface IGenerated : Low.IShape;"));
    }

    private sealed class GeneratorReference : AnalyzerReference
    {
        private static readonly ImmutableArray<ISourceGenerator> Generators = [new GeneratedContract().AsSourceGenerator()];

        public override string? FullPath => null;

        public override object Id => nameof(GeneratorReference);

        public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzers(string language) => [];

        public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzersForAllLanguages() => [];

        public override ImmutableArray<ISourceGenerator> GetGenerators(string language) => Generators;
    }
}

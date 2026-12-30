using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class NamedReferencesTests
{
    private const string Low = """
        global using Quote = Low.Order;
        namespace Low;
        public interface IStore { void Save(Order order); int Total { get; } }
        public class Order(int number) { public Order() : this(1) { } public int Number { get; set; } = number; public event System.Action Moved; public virtual void Run() => Moved?.Invoke(); public static Order Empty; public const int Limit = 3; }
        public sealed class MarkAttribute : System.Attribute { }
        public record Line(decimal Price);
        public static class Orders { public static int Twice(this Order order) => order.Number * 2; public static T Same<T>(T value) => value; }
        """;

    private const string High = """
        global using Alias = Low.Order;
        using System.Linq;
        using Short = Low.Line;
        namespace High;
        public partial class Derived : Low.Order { public override void Run() { base.Run(); _ = Number + Limit; } }
        public class Store : Low.IStore { void Low.IStore.Save(Low.Order order) { order.Run(); } public int Total => 1; }
        [Low.Mark] public class Marked { public Short Line = new(1m); public Low.Order Made = new(2); /* Order */ public string Text = nameof(Low.Order.Number) + "Order"; }
        """;

    private const string Parts = """
        namespace High;
        public partial class Derived { public Derived() : base(5) { } }
        """;

    private const string Aliased = """
        using Low;
        namespace High;
        public class User { public decimal Paid() => Orders.Same(new Low.Line(2m).Price); public int Of(Alias value) => value.Twice() + value.\u004Eumber; public Alias None() => Alias.Empty; public void Take(Low.IStore store) { store.Save(new()); Take2(new(3)); _ = store.Total; } private void Take2(Alias one) { one.Moved += Handler; } private void Handler() { } }
        """;

    private const string Far = "namespace Far; public class Order { public int Number; public void Run() { } } public class Line { }";

    private static readonly MetadataReference[] Runtime = [MetadataReference.CreateFromFile(typeof(object).Assembly.Location), MetadataReference.CreateFromFile(typeof(Enumerable).Assembly.Location)];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("T:Low.Order")]
    [InlineData("T:Low.IStore")]
    [InlineData("T:Low.MarkAttribute")]
    [InlineData("T:Low.Line")]
    [InlineData("T:Low.Orders")]
    [InlineData("M:Low.Order.#ctor(System.Int32)")]
    [InlineData("M:Low.Order.Run")]
    [InlineData("M:Low.IStore.Save(Low.Order)")]
    [InlineData("M:Low.Orders.Twice(Low.Order)")]
    [InlineData("M:Low.Orders.Same``1(``0)")]
    [InlineData("P:Low.Order.Number")]
    [InlineData("P:Low.IStore.Total")]
    [InlineData("P:Low.Line.Price")]
    [InlineData("E:Low.Order.Moved")]
    [InlineData("F:Low.Order.Empty")]
    [InlineData("F:Low.Order.Limit")]
    public async Task FindAsync_ForEveryWayASymbolCanBeUsed_AnswersWhatRoslynAnswers(string id)
    {
        using var workspace = new AdhocWorkspace();
        using var sync = new WorkspaceSync(AppContext.BaseDirectory, default);
        using var indexes = new WorkspaceIndexes(AppContext.BaseDirectory, sync);
        var solution = Loaded(workspace);
        var compilation = await solution.Projects.Single(static project => project.Name is "Low").GetCompilationAsync(Token);
        var symbol = DocumentationCommentId.GetFirstSymbolForDeclarationId(id, compilation!)!;

        var expected = await SymbolFinder.FindReferencesAsync(symbol, solution, Token);
        var actual = await NamedReferences.FindAsync(indexes, solution, symbol, Token);

        Assert.NotEmpty(Described(symbol, expected));
        Assert.Equal(Described(symbol, expected), Described(symbol, actual));
    }

    [Theory]
    [InlineData("FixtureSolution", 200)]
    [InlineData("ConditionalSolution", 10)]
    [InlineData("MultiTargetSolution", 5)]
    public async Task FindAsync_ForEverySymbolOfASolutionWithLinkedFilesAndTwoFrameworks_AnswersWhatRoslynAnswers(string fixture, int least)
    {
        using var registry = new WorkspaceRegistry();
        await registry.LoadAsync(Path.Combine(Fixtures.RepositoryRoot, "fixtures", fixture, fixture + ".slnx"), Token);
        var workspace = registry.All()[0];
        List<ISymbol> declared = [];

        foreach (var project in workspace.Solution.Projects)
            declared.AddRange((await SymbolFinder.FindSourceDeclarationsAsync(project, static _ => true, Token)).Where(static symbol => symbol is not INamespaceSymbol));

        Assert.True(declared.Count >= least, declared.Count + " symbols");

        foreach (var symbol in declared)
        {
            var expected = Described(symbol, await SymbolFinder.FindReferencesAsync(symbol, workspace.Solution, Token));
            var actual = Described(symbol, await NamedReferences.FindAsync(workspace.Indexes, workspace.Solution, symbol, Token));

            Assert.Equal((symbol.ToString(), string.Join('\n', expected.Order(StringComparer.Ordinal))), (symbol.ToString(), string.Join('\n', actual.Order(StringComparer.Ordinal))));
        }
    }

    private static string[] Described(ISymbol symbol, IEnumerable<ReferencedSymbol> found) =>
        [.. SourcePosition.Distinct(WrittenReferences.Of(symbol, found)).Select(static location => location.Document.Name + " " + location.Location.GetLineSpan() + " " + location.CandidateReason + " " + location.IsImplicit)];

    private static Solution Loaded(AdhocWorkspace workspace)
    {
        var low = Added(workspace.CurrentSolution, "Low", [], Low);
        var high = Added(low, "High", [low.Projects.Single().Id], High, Parts, Aliased);

        return Added(high, "Far", [low.Projects.Single().Id], Far);
    }

    private static Solution Added(Solution solution, string name, ProjectId[] references, params ReadOnlySpan<string> files)
    {
        var id = ProjectId.CreateNewId(name);
        var added = solution
            .AddProject(id, name, name, LanguageNames.CSharp)
            .WithProjectCompilationOptions(id, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .AddMetadataReferences(id, Runtime)
            .AddProjectReferences(id, references.Select(static reference => new ProjectReference(reference)));

        foreach (var (number, text) in files.ToArray().Index())
            added = added.AddDocument(DocumentId.CreateNewId(id), name + number + ".cs", SourceText.From(text), filePath: Path.Combine(AppContext.BaseDirectory, name, number + ".cs"));

        return added;
    }
}

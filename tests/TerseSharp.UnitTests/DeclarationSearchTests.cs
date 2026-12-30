using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class DeclarationSearchTests
{
    private const string Orders = """
        namespace Fixture.Trading.Orders;
        public interface IOrderService { void Submit(int id); int this[int index] { get; } event System.Action Changed; decimal Price { get; } }
        public partial class OrderService : IOrderService, System.IDisposable
        {
            private readonly int _orderCount, retryLimit;
            public const string Name = "order";
            void IOrderService.Submit(int id) { }
            int IOrderService.this[int index] => index;
            event System.Action IOrderService.Changed { add { } remove { } }
            decimal IOrderService.Price => 1;
            void System.IDisposable.Dispose() { }
            public void Submit() { }
            public void Submit(string text) { void Local() { } Local(); }
            public static OrderService operator +(OrderService left, OrderService right) => left;
            public static implicit operator int(OrderService service) => 1;
            public int this[string key] => 1;
            public event System.Action Submitted, Cancelled;
            ~OrderService() { }
            public sealed class Nested<TItem> { public TItem Item { get; set; } public enum Side { Buy, Sell } }
        }
        """;

    private const string Parts = """
        using System;
        namespace Fixture.Trading { namespace Orders { public partial class OrderService { partial void OnCreated(); partial void OnCreated() { } internal int \u0041ccount; } } }
        public sealed record Order(decimal Quantity, string Symbol) { public decimal Total => Quantity; }
        public readonly record struct Money(decimal Amount);
        public delegate void OrderHandler(object sender);
        public static class OrderExtensions { extension(string text) { public int Weight => 1; public bool IsOrder() => true; } public static int Twice(this int value) => value * 2; }
        public enum OrderKind { None, Limit }
        file sealed class Hidden { public void Üniçode() { } }
        #if NEVER
        public sealed class Inactive { }
        #endif
        """;

    private static readonly MetadataReference Runtime = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Queries =>
    [
        "Order", "order", "OrderService", "OServ", "OSvc", "IOS", "Submit", "submit", "IOrderService.Submit", "OrderService.Submit", "Trading.OrderService", "Fixture.Trading.Orders", "Orders",
        "Trading", "Fixture", "Nested", "Side", "Buy", "Item", "this", "this[]", "Quantity", "Amount", "EqualityContract", "PrintMembers", "ToString", "Equals", "GetHashCode", "Deconstruct", "Invoke",
        "BeginInvoke", "OrderHandler", "Weight", "IsOrder", "Twice", "Dispose", "IDisposableDispose", "System", "IDD", "Account", "Üniçode", "Hidden", "Inactive", "Local", "op_Addition", "Finalize",
        "value__", "_orderCount", "orderCount", "retryLimit", "Cancelled", "Changed", "Price", "get_Price", "OnCreated", "Missing", "order service", "Order*", "_", "1", "", " ", ".", "Order.", ".ctor", "#ctor", "Program",
    ];

    [Theory]
    [MemberData(nameof(Queries))]
    public async Task BoundAsync_ForEveryShapeOfName_AnswersWhatRoslynAnswers(string query)
    {
        using var workspace = new AdhocWorkspace();
        using var words = new SourceWordIndex();
        var project = Loaded(workspace, Orders, Parts, "namespace Fixture; public sealed class Unrelated { public void Run() { } public override bool Equals(object other) => false; public override string ToString() => string.Empty; public override int GetHashCode() => 1; public int Invoke, EqualityContract, Deconstruct, PrintMembers, IDD, System; }");
        var search = new DeclarationSearch(words.Written, await words.OfAsync(project.Solution, Token), new NamePattern(query));

        var expected = await SymbolFinder.FindSourceDeclarationsWithPatternAsync(project, query, Token);
        var actual = await search.BoundAsync(project, await search.LocatedAsync(project, Token), Token);

        Assert.Equal(Described(expected), Described(actual));
    }

    private static string[] Described(IEnumerable<ISymbol> symbols) =>
        [.. symbols.Select(static symbol => symbol.Kind + " " + symbol.ToDisplayString() + " " + string.Join(',', symbol.Locations.Select(static location => location.GetLineSpan()))).Order(StringComparer.Ordinal)];

    private static Project Loaded(AdhocWorkspace workspace, params ReadOnlySpan<string> files)
    {
        var project = workspace.AddProject("Demo", LanguageNames.CSharp);
        var solution = project.Solution
            .WithProjectCompilationOptions(project.Id, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .WithProjectParseOptions(project.Id, new CSharpParseOptions(LanguageVersion.Preview))
            .AddMetadataReference(project.Id, Runtime);

        foreach (var (number, text) in files.ToArray().Index())
            solution = solution.AddDocument(DocumentId.CreateNewId(project.Id), number + ".cs", SourceText.From(text));

        return solution.GetProject(project.Id)!;
    }
}

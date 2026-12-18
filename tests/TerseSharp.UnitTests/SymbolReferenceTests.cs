using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class SymbolReferenceTests
{
    [Theory]
    [InlineData("M:Ns.Type.Member(Ns.Arg)")]
    [InlineData("T:Ns.Type")]
    [InlineData("P:Ns.Type.Value")]
    [InlineData("F:Ns.Type.Field")]
    public void IsDocumentationId_ForARealId_IsTrue(string text) =>
        Assert.True(SymbolReference.IsDocumentationId(text));

    [Theory]
    [InlineData("OrderService.Submit")]
    [InlineData("Submit")]
    [InlineData("OrderService.Submit(Order)")]
    [InlineData("a:b")]
    public void IsDocumentationId_ForAName_IsFalse(string text) =>
        Assert.False(SymbolReference.IsDocumentationId(text));

    [Fact]
    public void Parse_ForABareName_TakesTheMemberOnly()
    {
        var query = SymbolReference.Parse("Submit")!.Value;

        Assert.Null(query.ContainingType);
        Assert.Equal("Submit", query.Member);
        Assert.Null(query.Parameters);
    }

    [Fact]
    public void Parse_ForAQualifiedName_SplitsTheContainingType()
    {
        var query = SymbolReference.Parse("OrderService.Submit")!.Value;

        Assert.Equal("OrderService", query.ContainingType);
        Assert.Equal("Submit", query.Member);
    }

    [Theory]
    [InlineData("OrderService.Submit()", 0)]
    [InlineData("OrderService.Submit(Order)", 1)]
    [InlineData("OrderService.Submit(Order, int)", 2)]
    [InlineData("OrderService.Submit(Dictionary<string,int>)", 1)]
    [InlineData("OrderService.Submit(Func<int,int>, CancellationToken)", 2)]
    [InlineData("OrderService.Submit(int[], Dictionary<string, List<int>>)", 2)]
    public void Parse_CountsParametersAtNestingDepthZero(string text, int expected) =>
        Assert.Equal(expected, SymbolReference.Parse(text)!.Value.Parameters!.Count);

    [Fact]
    public void Parse_KeepsEachParameterTypeText()
    {
        var query = SymbolReference.Parse("Reconcile(Dictionary<string, int>, Order)")!.Value;

        Assert.Equal(["Dictionary<string, int>", "Order"], query.Parameters);
    }

    [Fact]
    public void Parse_ForAnEmptyName_ReturnsNull() =>
        Assert.Null(SymbolReference.Parse("   "));

    [Theory]
    [InlineData("Weigh((Order Left, Order Right))", 1)]
    [InlineData("Submit((int, int), string)", 2)]
    [InlineData("Submit(Boxed<Order>)", 1)]
    public void Parse_ForAParenthesizedParameterType_StripsOnlyTheParameterListItself(string text, int expected) =>
        Assert.Equal(expected, SymbolReference.Parse(text)!.Value.Parameters!.Count);

    [Fact]
    public void Parse_ForATupleParameter_KeepsItsOwnParentheses()
    {
        var query = SymbolReference.Parse("Weigh((Order Left, Order Right))")!.Value;

        Assert.Equal(["(Order Left, Order Right)"], query.Parameters);
    }

    [Theory]
    [InlineData("Reconcile(Order,)", 2)]
    [InlineData("Reconcile(Order, )", 2)]
    [InlineData("Reconcile(,)", 2)]
    [InlineData("Reconcile(, Order)", 2)]
    [InlineData("Reconcile(Order)", 1)]
    public void Parse_ForAnEmptyParameterSlot_KeepsItsArity(string text, int expected) =>
        Assert.Equal(expected, SymbolReference.Parse(text)!.Value.Parameters!.Count);

    [Theory]
    [InlineData("BuildTools..ctor", "BuildTools", ".ctor")]
    [InlineData("Fixture.Trading.Scattered..ctor(int)", "Fixture.Trading.Scattered", ".ctor")]
    [InlineData("Registry..cctor", "Registry", ".cctor")]
    [InlineData("BuildTools.#ctor", "BuildTools", ".ctor")]
    [InlineData("Parser.ctor", "Parser", "ctor")]
    public void Parse_ForAMetadataConstructorName_SplitsBeforeTheConstructorsOwnDot(string text, string container, string member)
    {
        var query = SymbolReference.Parse(text)!.Value;

        Assert.Equal(container, query.ContainingType);
        Assert.Equal(member, query.Member);
    }

    [Theory]
    [InlineData("M:TerseSharp.Core.Errors.FileLocked(string)", "TerseSharp.Core.Errors.FileLocked(string)")]
    [InlineData("M:A.B.F(string)~System.Int32", "A.B.F(string)")]
    [InlineData("M:A.B.Healthy", "A.B.Healthy()")]
    [InlineData("M:A.B.#ctor(int)", "A.B.#ctor(int)")]
    [InlineData("T:A.B", "A.B")]
    [InlineData("P:A.B.Name", "A.B.Name")]
    [InlineData("F:A.B.count", "A.B.count")]
    [InlineData("E:A.B.Changed", "A.B.Changed")]
    public void AsName_ForAMappableDocumentationId_KeepsTheQualifierAndTheParameterList(string id, string expected) =>
            Assert.Equal(expected, SymbolReference.AsName(id));

    [Theory]
    [InlineData("N:A.B")]
    [InlineData("M:A.B.F``1(``0)")]
    [InlineData("T:A.List`1")]
    [InlineData("M:A.B.F(System.Collections.Generic.List{System.String})")]
    [InlineData("M:A.B.F(System.Int32@)")]
    [InlineData("M:A.B.F(System.Int32*)")]
    [InlineData("M:A.B.A#IHandler#Handle(int)")]
    [InlineData("M:A.B.op_Implicit(A.B)~System.Int32")]
    [InlineData("A.B.F(string)")]
    public void AsName_ForAnIdTheNamePathCannotProve_ReturnsNull(string id) =>
        Assert.Null(SymbolReference.AsName(id));

    [Fact]
    public void Abbreviated_ForAnOverloadedConstructor_NamesTheTypeAndItsShortParameterTypesThatParseBackToTheSameConstructor()
    {
        var constructor = Constructors("namespace A.B { public sealed class Order { } public sealed class Service { public Service(Order order, int count) { } public Service() { } } }", "A.B.Service")[0];
        var reference = SymbolReference.Abbreviated(constructor, overloaded: true);
        var query = SymbolReference.Parse(reference)!.Value;

        Assert.Equal("Service.#ctor(Order, int)", reference);
        Assert.True(SymbolReference.Matches(constructor, query));
    }

    [Fact]
    public void Abbreviated_ForTheOnlyConstructor_IsTheTypeAndTheConstructorMarkerAlone()
    {
        var constructor = Constructors("namespace A { public sealed class Outer { public sealed class Inner { public Inner(string name) { } } } }", "A.Outer+Inner")[0];

        Assert.Equal("Outer.Inner.#ctor", SymbolReference.Abbreviated(constructor, overloaded: false));
        Assert.True(SymbolReference.RoundTrips(constructor));
    }

    [Fact]
    public void RoundTrips_ForAStaticConstructor_IsFalseSoItKeepsItsDocumentationId()
    {
        var holder = Compiled("public sealed class Holder { static Holder() { } }").GetTypeByMetadataName("Holder")!;

        Assert.False(SymbolReference.RoundTrips(holder.StaticConstructors[0]));
    }

    private static IMethodSymbol[] Constructors(string source, string type) =>
        [.. Compiled(source).GetTypeByMetadataName(type)!.InstanceConstructors];

    private static CSharpCompilation Compiled(string source) =>
        CSharpCompilation.Create("references", [CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken)], [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);
}

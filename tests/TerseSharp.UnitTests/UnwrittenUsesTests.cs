using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class UnwrittenUsesTests
{
    [Theory]
    [InlineData("public static implicit operator int(A a) => 1;", "a conversion")]
    [InlineData("public B GetEnumerator() => null;", "foreach")]
    [InlineData("public int Current => 1; public bool MoveNext() => false;", "foreach")]
    [InlineData("public int Current => 1;", null)]
    [InlineData("public void Dispose() { }", "using")]
    [InlineData("protected virtual void Dispose(bool disposing) { }", null)]
    [InlineData("public static void Dispose() { }", null)]
    [InlineData("public B GetAwaiter() => null;", "await")]
    [InlineData("public void Deconstruct(out int b, out int c) { }", "a deconstruction")]
    [InlineData("public static void Deconstruct(this B b, out int c) { }", "a deconstruction")]
    [InlineData("public void Add(int item) { }", "a collection initializer")]
    [InlineData("public A Select(System.Func<int, int> pick) => this;", "a query")]
    [InlineData("public void Select(int index) { }", null)]
    [InlineData("public void Open() { }", null)]
    public void Read_ForAMemberTheLanguageCallsItself_NamesTheConstruct(string members, string? expected) =>
        Assert.Equal(expected, UnwrittenUses.Read(First("class A : I { " + members + " }")));

    [Theory]
    [InlineData("interface I; class A : I { public void Add(int item) { } }", "Add", null)]
    [InlineData("class A : System.Collections.Generic.List<int> { public void Add(string item) { } }", "Add", "a collection initializer")]
    [InlineData("interface I; class A : I { public void Dispose() { } }", "Dispose", null)]
    [InlineData("class A : System.IDisposable { public void Dispose() { } }", "Dispose", "using")]
    [InlineData("ref struct A { public void Dispose() { } }", "Dispose", "using")]
    [InlineData("class A { public System.Threading.Tasks.ValueTask DisposeAsync() => default; }", "DisposeAsync", "using")]
    [InlineData("class A { public int Add(int left, int right) => left + right; }", "Add", null)]
    [InlineData("class A { public void Add(int item) { } } class B : A, System.Collections.IEnumerable { public System.Collections.IEnumerator GetEnumerator() => null; }", "Add", "a collection initializer")]
    [InlineData("class A { public void Dispose() { } } class B : A, System.IDisposable;", "Dispose", "using")]
    [InlineData("interface I { void Add(int item); } class A : System.Collections.Generic.List<int>, I { void I.Add(int item) { } }", "I.Add", null)]
    [InlineData("class A : System.IDisposable { void System.IDisposable.Dispose() { } }", "System.IDisposable.Dispose", "using")]
    public async Task ConfirmedAsync_ForAMemberOnlySomeTypesOfferTheLanguage_AsksTheTypeAndItsDerivedOnes(string source, string member, string? expected)
    {
        var token = TestContext.Current.CancellationToken;

        using var loaded = await TemporaryWorkspace.OpenAsync(token);

        var project = Added(loaded.Workspace.Solution.Projects.Single(), "A.cs", source);
        var symbol = (await project.GetCompilationAsync(token))!.GetTypeByMetadataName("A")!.GetMembers(member).Single();
        var reach = await UnwrittenSymbols.ConfirmedAsync(InactiveReach.Of(project.Solution, symbol, null), symbol, project.Solution, token);

        Assert.Equal(expected, reach.Unwritten.SingleOrDefault());
    }

    [Theory]
    [InlineData("Shelf", null)]
    [InlineData("Bag", "a collection initializer")]
    public async Task ConfirmedAsync_ForAnEditOfOneTypeOfAFile_JudgesThatTypeAlone(string type, string? expected)
    {
        const string Member = " { public void Add(int item) { } }";
        const string Source = "class Shelf" + Member + " class Bag : System.Collections.Generic.List<string>" + Member;
        var token = TestContext.Current.CancellationToken;

        using var loaded = await TemporaryWorkspace.OpenAsync(token);

        var before = Added(loaded.Workspace.Solution.Projects.Single(), "Both.cs", Source).Solution;
        var id = before.Projects.Single().Documents.Single(static document => document.Name is "Both.cs").Id;
        var at = Source.IndexOf("public void", Source.IndexOf("class " + type, StringComparison.Ordinal), StringComparison.Ordinal);
        var after = before.WithDocumentText(id, SourceText.From(Source.Remove(at, "public void Add(int item) { }".Length)));
        var change = new SolutionChange(before, after, [id], loaded.Workspace.Root);
        var altered = AlteredNames.Between([(await before.GetDocument(id)!.GetSyntaxRootAsync(token))!], [(await after.GetDocument(id)!.GetSyntaxRootAsync(token))!]);

        Assert.Equal(expected, (await UnwrittenSymbols.ConfirmedAsync(InactiveReach.Of(change, altered), change, altered, token)).Unwritten.SingleOrDefault());
    }

    [Theory]
    [InlineData("class Open;\n", null)]
    [InlineData("#if NEVER\nclass Hidden;\n#endif\n", "NOTE using can use it without writing its name, which is not looked for in the code this load does not compile - load_workspace configuration= or targetFramework= loads the build that compiles it")]
    public async Task NotedAsync_OfAMemberUsedWithoutItsName_SaysSoOnlyWhereCodeIsHidden(string other, string? expected)
    {
        var token = TestContext.Current.CancellationToken;

        using var loaded = await TemporaryWorkspace.OpenAsync(token);

        var project = loaded.Workspace.Solution.Projects.Single();
        var chest = Added(project, "Chest.cs", "public sealed class Chest : System.IDisposable { public void Dispose() { } }");
        var edited = Added(chest, "Other.cs", other);
        var compilation = await edited.GetCompilationAsync(token);
        var dispose = compilation!.GetTypeByMetadataName("Chest")!.GetMembers("Dispose").Single();

        Assert.Equal(expected, await UnwrittenUses.NotedAsync(null, new(loaded.Workspace, edited.Solution, InactiveReach.Of(edited.Solution, dispose, null)), token));
    }

    private static Project Added(Project project, string name, string source) =>
        project.AddDocument(name, SourceText.From(source), filePath: Path.Combine(Path.GetDirectoryName(project.FilePath)!, name)).Project;

    private static MemberDeclarationSyntax First(string source) =>
        CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken)
            .GetRoot(TestContext.Current.CancellationToken)
            .DescendantNodes()
            .OfType<MemberDeclarationSyntax>()
            .ElementAt(1);
}

using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;
using TerseSharp.UnitTests.Impact;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class ColdOutlineTests
{
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Solution")]
    private static extern void SetSolution(LoadedWorkspace workspace, Solution solution);

    [Fact]
    public async Task FileAsync_WhenTheCompilationOutlastsTheWait_AnswersTheSyntaxOutlineTaggedHeuristic()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var document = loaded.Document("OrderService.cs");
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gated = DocumentInfo.Create(DocumentId.CreateNewId(document.Project.Id), "Gated.cs", loader: new GatedTextLoader(opened.Task));
        SetSolution(loaded.Workspace, loaded.Workspace.Solution.AddDocument(gated));
        ColdOutline.BudgetOverride.Value = TimeSpan.Zero;

        try
        {
            var outline = await OutlineService.FileAsync(loaded.Workspace, document.FilePath!, true, "short", false, TestContext.Current.CancellationToken)
                .WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);

            Assert.True(outline.IsOk, outline.Error?.Message);
            Assert.Contains("OrderService.Submit", outline.Value!, StringComparison.Ordinal);
            Assert.Contains("HEURISTIC parsed from syntax", outline.Value!, StringComparison.Ordinal);
        }
        finally
        {
            opened.SetResult();
        }
    }

    [Fact]
    public async Task FileAsync_WhenTheCompilationIsReady_AnswersTheSemanticOutlineWithNoSyntaxNote()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var document = loaded.Document("OrderService.cs");
        await document.Project.GetCompilationAsync(TestContext.Current.CancellationToken);
        ColdOutline.BudgetOverride.Value = TimeSpan.Zero;

        var outline = await OutlineService.FileAsync(loaded.Workspace, document.FilePath!, true, "short", false, TestContext.Current.CancellationToken);

        Assert.True(outline.IsOk, outline.Error?.Message);
        Assert.DoesNotContain("HEURISTIC parsed from syntax", outline.Value!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FileAsync_WhileTheCompilationCannotFinish_AnswersEveryProvableFileAsTheCompilationLaterDoes()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var project = loaded.Document("OrderService.cs").Project;
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var path = Path.Combine(loaded.Files.ProjectDirectory, "Gated.cs");
        await File.WriteAllTextAsync(path, string.Empty, TestContext.Current.CancellationToken);
        SetSolution(loaded.Workspace, loaded.Workspace.Solution.AddDocument(DocumentInfo.Create(DocumentId.CreateNewId(project.Id), "Gated.cs", loader: new GatedTextLoader(opened.Task), filePath: path)));
        ColdOutline.BudgetOverride.Value = TimeSpan.Zero;
        var early = new Dictionary<string, string>(StringComparer.Ordinal);

        try
        {
            foreach (var document in project.Documents)
                early[document.FilePath!] = (await OutlineService.FileAsync(loaded.Workspace, document.FilePath!, true, "short", false, TestContext.Current.CancellationToken)).Value!;
        }
        finally
        {
            opened.SetResult();
        }

        var written = early.Where(static entry => !entry.Value.Contains("HEURISTIC parsed from syntax", StringComparison.Ordinal)).ToArray();
        ColdOutline.BudgetOverride.Value = null;
        await loaded.Workspace.Solution.GetProject(project.Id)!.GetCompilationAsync(TestContext.Current.CancellationToken);

        foreach (var (file, outline) in written)
            Assert.Equal((await OutlineService.FileAsync(loaded.Workspace, file, true, "short", false, TestContext.Current.CancellationToken)).Value, outline);

        Assert.Contains(written, static entry => entry.Key.EndsWith("OrderService.cs", StringComparison.Ordinal));
        Assert.DoesNotContain(written, static entry => entry.Key.EndsWith("SplitHandler.cs", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("public class Sample : IOrderRepository { public void Add(Order order) { } public void Add(OrderId id) { } }", true)]
    [InlineData("public static class Sample { public static int Of(Order order) => 1; public static int Of(OrderId id, string? name = null) => 2; }", true)]
    [InlineData("public class Sample : Gateway { public void Send(Order order) { } public void Send(OrderId id) { } }", false)]
    [InlineData("public interface ISample : IOrderRepository { void Put(Order order); void Put(OrderId id); }", false)]
    [InlineData("public class Holder { public class Inner { } public void Put(Inner inner) { } public void Put(int inner) { } }", false)]
    [InlineData("public class Sample { public void Put(OrderId? id) { } public void Put(Order? order) { } }", false)]
    [InlineData("public class Sample { public T Same<T>(T value) => value; }", false)]
    [InlineData("public partial class Sample { public int Count() => 1; }", false)]
    [InlineData("public class Sample { public System.Int32 Count() => 1; }", false)]
    [InlineData("public class Sample { public void Wait(System.Threading.CancellationToken token = default) { } }", false)]
    [InlineData("public record Sample(int X) { public int Y { get; init; } public bool Equals(Order other) => false; }", true)]
    [InlineData("public record Sample(int X) { public (Order First, int Second)? Pair { get; init; } public Order[]? All { get; init; } }", true)]
    [InlineData("public class Sample { public int this[int index] => index; }", false)]
    [InlineData("using Id = System.Int64; public class Sample { public Id Count() => 1; }", false)]
    public async Task FileAsync_OnAColdProject_AnswersFromTheFileOnlyWhereItsTextProvesTheAnswer(string text, bool isProven)
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var document = loaded.Document("OrderSide.cs");
        var spaced = text.StartsWith("using", StringComparison.Ordinal) ? text.Replace("; public", ";\nnamespace Fixture.Trading;\npublic", StringComparison.Ordinal) : "namespace Fixture.Trading;\n" + text;
        SetSolution(loaded.Workspace, loaded.Workspace.Solution.WithDocumentText(document.Id, SourceText.From(spaced)));
        var changed = loaded.Document("OrderSide.cs");

        var written = await ColdOutline.WrittenModelAsync(changed, areFieldsShown: false, TestContext.Current.CancellationToken);
        var cold = await OutlineService.FileAsync(loaded.Workspace, document.FilePath!, true, "short", false, TestContext.Current.CancellationToken);
        await changed.Project.GetCompilationAsync(TestContext.Current.CancellationToken);
        var warm = await OutlineService.FileAsync(loaded.Workspace, document.FilePath!, true, "short", false, TestContext.Current.CancellationToken);

        Assert.Equal(isProven, written is not null);
        Assert.Equal(warm.Value, cold.Value);
    }

    [Theory]
    [InlineData("global using Cents = System.Int64;", "public class Sample { public Cents Paid() => 1; }", "long")]
    [InlineData("global using static Fixture.Trading.Nesting; namespace Fixture.Trading { public static class Nesting { public class Slot; } }", "public class Sample { public void Put(Slot slot) { } public void Put(int id) { } }", "Nesting.Slot")]
    public async Task FileAsync_WhereAGeneratorMayAddAGlobalUsing_WaitsForTheCompilation(string made, string text, string shown)
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var document = loaded.Document("OrderSide.cs");
        var generator = new GeneratorReference(new TextGenerator(made).AsSourceGenerator());
        SetSolution(loaded.Workspace, loaded.Workspace.Solution.WithDocumentText(document.Id, SourceText.From("namespace Fixture.Trading;\n" + text)).AddAnalyzerReference(document.Project.Id, generator));
        var changed = loaded.Document("OrderSide.cs");

        var cold = await OutlineService.FileAsync(loaded.Workspace, document.FilePath!, true, "short", false, TestContext.Current.CancellationToken);
        await changed.Project.GetCompilationAsync(TestContext.Current.CancellationToken);
        var warm = await OutlineService.FileAsync(loaded.Workspace, document.FilePath!, true, "short", false, TestContext.Current.CancellationToken);

        Assert.Contains(shown, warm.Value!, StringComparison.Ordinal);
        Assert.Equal(warm.Value, cold.Value);
        Assert.Null(await ColdOutline.WrittenModelAsync(changed, areFieldsShown: false, TestContext.Current.CancellationToken));
    }
}

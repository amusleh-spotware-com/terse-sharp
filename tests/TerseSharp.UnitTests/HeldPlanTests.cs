using TerseSharp.Core;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class HeldPlanTests
{
    private const string A = "src/A.cs";
    private const string B = "src/B.cs";

    private static readonly string Root = OperatingSystem.IsWindows() ? @"C:\held" : "/held";

    private static readonly Dictionary<string, string> Disk = new(StringComparer.Ordinal) { [A] = "class A;\n", [B] = "class B;\n" };

    [Fact]
    public async Task ComposedAsync_ForSeveralTokensOfOneFile_AppliesEachToTheTextTheEarlierOneLeaves()
    {
        var plan = await ComposedAsync([Edited("r1", new FileService.TextEdit("class A;", "class A1;", Path: A)), Edited("r2", new FileService.TextEdit("class A1;", "class A2;", Path: "src/./A.cs"))]);

        FileService.FileWrite[] expected = [new(A, "class A2;\n", Base: Disk[A])];
        Assert.Equal(expected, plan.Value?.Files);
        Assert.Equal(true, plan.Value?.Overwrite);
    }

    [Fact]
    public async Task ComposedAsync_ForAWriteAnEditAndACreation_HoldsEveryFileWithItsFinalText()
    {
        var plan = await ComposedAsync(
            [Written("r1", "src/New.cs", "class New;\n"), Edited("r2", new FileService.TextEdit(NewText: "class Created;\n", Path: "src/Created.cs"))],
            new FileService.TextEdit("class New;", "sealed class New;", Path: "src/New.cs"),
            new FileService.TextEdit("class B;", "sealed class B;", Path: B));

        FileService.FileWrite[] expected = [new("src/New.cs", "sealed class New;\n"), new("src/Created.cs", "class Created;\n"), new(B, "sealed class B;\n", Base: Disk[B])];
        Assert.Equal(expected, plan.Value?.Files);
        Assert.Equal(false, plan.Value?.Overwrite);
    }

    [Fact]
    public async Task ComposedAsync_ForATokenWhoseAnchorIsGone_NamesTheTokenAndKeepsNoPlan()
    {
        var plan = await ComposedAsync([Edited("r1", new FileService.TextEdit("class A;", "class A1;", Path: A)), Edited("r2", new FileService.TextEdit("class C;", "class D;", Path: B))]);

        Assert.False(plan.IsOk);
        Assert.StartsWith("nothing was written, because r2 does not apply to 'src/B.cs': FAILED edit 1", plan.Error?.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ComposedAsync_ForAWholeFileOverAnEarlierEdit_IsRefusedInsteadOfDroppingTheEdit()
    {
        var plan = await ComposedAsync([Edited("r1", new FileService.TextEdit("class A;", "class A1;", Path: A)), Written("r2", A, "class Z;\n")]);

        Assert.Equal("r2 replaces src/A.cs whole, and r1 already changes that file", plan.Error?.Message);
    }

    [Fact]
    public async Task ComposedAsync_ForAnOccurrenceCountedBeforeAnotherTokenChangedTheFile_IsRefused()
    {
        var plan = await ComposedAsync([Edited("r1", new FileService.TextEdit("class A;", "class A; class A;", Path: A)), Edited("r2", new FileService.TextEdit("class A;", "class Z;", Occurrence: 1, Path: A))]);

        Assert.StartsWith("r2 picks its match in src/A.cs with an occurrence= counted before", plan.Error?.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ComposedAsync_ForAnExpandingEditThatAlreadyLanded_SkipsItAndSaysSo()
    {
        var plan = await ComposedAsync([Edited("r1", new FileService.TextEdit("class", "class A;", Path: A)), Edited("r2", new FileService.TextEdit("class B;", "class B2;", Path: B))]);

        FileService.FileWrite[] expected = [new(B, "class B2;\n", Base: Disk[B])];
        Assert.Equal(expected, plan.Value?.Files);
        Assert.StartsWith("NOTE an edit of r1 was skipped: src/A.cs already holds its newText", Assert.Single(plan.Value?.Notes ?? []), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ComposedAsync_ForAPassedEditWithoutAPath_NeedsOneOnceTheTokensChangeTwoFiles()
    {
        var passed = new FileService.TextEdit("class A1;", "class A2;");
        var lone = await ComposedAsync([Edited("r1", new FileService.TextEdit("class A;", "class A1;", Path: A))], passed);
        var pair = await ComposedAsync([Edited("r1", new FileService.TextEdit("class A;", "class A1;", Path: A), new("class B;", "class B1;", Path: B))], passed);

        Assert.Equal("class A2;\n", Assert.Single(lone.Value?.Files ?? []).Content);
        Assert.Equal("edits[0] carries no path and the tokens change 2 files", pair.Error?.Message);
    }

    [Theory]
    [InlineData("done\nretryWith=r1,r22", "done\nnote\nretryWith=r1,r22")]
    [InlineData("done\nretryWith=r1,r22 applies this preview", "done\nnote\nretryWith=r1,r22 applies this preview")]
    [InlineData("done\nretryWith=r1,", "done\nretryWith=r1,\nnote")]
    public void Appended_BesideAListOfTokens_KeepsTheListOnTheLastLine(string answer, string expected) =>
        Assert.Equal(expected, TrailingToken.Appended(answer, "note"));

    private static Task<Result<HeldPlan>> ComposedAsync(RejectedEdit[] held, params FileService.TextEdit[] passed) =>
        HeldPlan.ComposedAsync(new PlannedFiles(Root, static (edit, _) => Task.FromResult(Read(edit.Path ?? string.Empty))), held, passed, TestContext.Current.CancellationToken);

    private static Result<string> Read(string path) =>
        Disk.TryGetValue(path, out var text) ? Result.Ok(text) : Result.Fail<string>(Errors.DocumentNotFound(path));

    private static RejectedEdit Edited(string token, params FileService.TextEdit[] edits) =>
        new(token, Root, "edit_text", Array.ConvertAll(edits, static edit => edit.Path ?? string.Empty), [], [], null, [], Edits: edits);

    private static RejectedEdit Written(string token, string path, string content) =>
        new(token, Root, "write_text", [path], [content], [], null, []);
}

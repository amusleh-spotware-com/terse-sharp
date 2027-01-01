using TerseSharp.Core;
using TerseSharp.Server;
using TerseSharp.Server.Tools;

namespace TerseSharp.UnitTests;

public sealed class HeldPlanTests
{
    private const string A = "src/A.cs";
    private const string B = "src/B.cs";
    private const string Notes = "src/notes.md";
    private const string Windows = "src/windows.md";

    private static readonly string Root = OperatingSystem.IsWindows() ? @"C:\held" : "/held";

    private static readonly Dictionary<string, string> Disk = new(StringComparer.Ordinal) { [A] = "class A;\n", [B] = "class B;\n", [Notes] = "## One\nfirst\n## Two\nsecond\n", [Windows] = "## One\r\nfirst\r\n## Two\r\nsecond\r\n" };

    [Fact]
    public async Task ComposedAsync_ForSeveralTokensOfOneFile_AppliesEachToTheTextTheEarlierOneLeaves()
    {
        var plan = await ComposedAsync([Edited("r1", new FileService.TextEdit("class A;", "class A1;", Path: A)), Edited("r2", new FileService.TextEdit("class A1;", "class A2;", Path: "src/./A.cs"))]);

        FileService.FileWrite[] expected = [new(A, "class A2;\n") { Plan = PlannedOrigin.Edited(Disk[A]) }];
        Assert.Equal(expected, plan.Value?.Files);
    }

    [Fact]
    public async Task ComposedAsync_ForAWriteAnEditAndACreation_HoldsEveryFileWithItsFinalText()
    {
        var plan = await ComposedAsync(
            [Written("r1", "src/New.cs", "class New;\n"), Edited("r2", new FileService.TextEdit(NewText: "class Created;\n", Path: "src/Created.cs"))],
            new FileService.TextEdit("class New;", "sealed class New;", Path: "src/New.cs"),
            new FileService.TextEdit("class B;", "sealed class B;", Path: B));

        FileService.FileWrite[] expected =
        [
            new("src/New.cs", "sealed class New;\n") { Plan = new PlannedOrigin(null, []) },
            new("src/Created.cs", "class Created;\n") { Plan = PlannedOrigin.Edited(string.Empty) },
            new(B, "sealed class B;\n") { Plan = PlannedOrigin.Edited(Disk[B]) },
        ];
        Assert.Equal(expected, plan.Value?.Files);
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

        FileService.FileWrite[] expected = [new(B, "class B2;\n") { Plan = PlannedOrigin.Edited(Disk[B]) }];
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

    [Theory]
    [InlineData("## One", null, "r2 replaces lines of src/notes.md that r1 changes, so that change would be lost without a word")]
    [InlineData(null, "## One\n...\n## Two", "r2 replaces lines of src/notes.md that r1 changes, so that change would be lost without a word")]
    [InlineData("## Two", null, null)]
    public async Task ComposedAsync_ForATokenThatReplacesLinesAnEarlierOneChanged_IsRefusedInsteadOfLosingThem(string? section, string? anchor, string? refusal)
    {
        var changed = Edited("r1", new FileService.TextEdit("first", "FIRST", Path: Notes));
        var replacing = new FileService.TextEdit(anchor, "## Done\n", Section: section, Path: Notes);

        var plan = await ComposedAsync([changed, Edited("r2", replacing)]);
        var layered = await ComposedAsync([changed, Edited("r2", replacing) with { Layer = new HeldLayer() }]);
        var passed = await ComposedAsync([changed], replacing);

        Assert.Equal(refusal, plan.Error?.Message);
        Assert.True(layered.IsOk);
        Assert.Equal(passed.Value?.Files, layered.Value?.Files);
    }

    [Fact]
    public async Task ComposedAsync_ForTokensWithImports_GivesEachFileOnlyThoseOfItsOwnTokens()
    {
        var plan = await ComposedAsync(
            [
                Edited("r1", new FileService.TextEdit("class A;", "class A1;", Path: A)) with { Usings = ["System.IO"] },
                Edited("r2", new FileService.TextEdit("class B;", "class B1;", Path: B)),
                Edited("r3", new FileService.TextEdit("class A1;", "class A2;", Path: A)) with { Usings = ["System.Text", "System.IO"] },
            ]);

        Assert.Equal(["System.IO", "System.Text"], plan.Value?.Files[0].Plan?.Usings);
        Assert.Empty(plan.Value?.Files[1].Plan?.Usings ?? ["none was planned"]);
    }

    [Fact]
    public async Task ComposedAsync_ForAPassedEditWithADotsLine_SaysWhichLinesItReplaced()
    {
        var plan = await ComposedAsync([Edited("r1", new FileService.TextEdit("first", "FIRST", Path: Notes))], new FileService.TextEdit("## One\n...\n## Two", "## Both", Path: Notes));

        Assert.EndsWith("3 lines replaced, 1-3", Assert.Single(plan.Value?.Notes ?? []), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ComposedAsync_ForFlagsHeldInTheMiddleOfAList_GivesThemOnlyToTheFilesBeforeThem()
    {
        var flags = Edited("r3") with { Layer = new HeldLayer(["System.Text"], Force: true, Overwrite: true) };
        var plan = await ComposedAsync([Written("r1", "src/Early.cs", "class Early;\n") with { Usings = ["System.IO"] }, flags, Written("r4", "src/Late.cs", "class Late;\n")]);
        var dropped = await ComposedAsync([Written("r1", "src/Early.cs", "class Early;\n") with { Usings = ["System.IO"] }, flags with { Layer = new HeldLayer([]) }]);

        Assert.True(plan.Value?.Files is [{ Force: true, Plan.Overwrite: true }, { Force: false, Plan.Overwrite: false }]);
        Assert.Equal(["System.IO", "System.Text"], plan.Value?.Files[0].Plan?.Usings);
        Assert.Empty(plan.Value?.Files[1].Plan?.Usings ?? ["none was planned"]);
        Assert.Empty(dropped.Value?.Files[0].Plan?.Usings ?? ["none was planned"]);
    }

    [Theory]
    [InlineData("## One", null)]
    [InlineData("## Two", "r2 replaces lines of src/windows.md that r1 changes, so that change would be lost without a word")]
    public async Task ComposedAsync_ForAHeldFileWithOtherLineEndingsThanTheDisk_ComparesTheLinesAlone(string section, string? refusal)
    {
        var plan = await ComposedAsync([Written("r1", Windows, "## One\nfirst\n## Two\nCHANGED\n"), Edited("r2", new FileService.TextEdit(NewText: section + "\ndone\n", Section: section, Path: Windows))]);

        Assert.Equal(refusal, plan.Error?.Message);
        Assert.DoesNotContain("before r1", plan.Error?.Remedy ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Relisted_ForAWriteThatReachedDiskBeforeTheBuildHostDied_NeverSaysNothingLanded()
    {
        var landed = Errors.TransientLanded(new InvalidOperationException("gone"), [A], []);

        var answer = FileTools.Relisted(Result.Fail<string>(landed), dryRun: false, static () => "r1,r2");

        Assert.Equal(landed.Render(), answer);
        Assert.EndsWith("\nretryWith=r1,r2", FileTools.Relisted(Result.Fail<string>(Errors.Overtaken([A])), dryRun: false, static () => "r1,r2"), StringComparison.Ordinal);
    }

    private static async Task<Result<HeldPlan>> ComposedAsync(RejectedEdit[] held, params FileService.TextEdit[] passed)
    {
        var files = new PlannedFiles(Root, static (edit, _) => Task.FromResult(Read(edit.Path ?? string.Empty)));

        return await HeldPlan.MisfitAsync(files, held, TestContext.Current.CancellationToken) is { } misfit
            ? Result.Fail<HeldPlan>(misfit)
            : await HeldPlan.ComposedAsync(files, passed, new HeldLayer(), TestContext.Current.CancellationToken);
    }

    private static Result<string> Read(string path) =>
        Disk.TryGetValue(path, out var text) ? Result.Ok(text) : Result.Fail<string>(Errors.DocumentNotFound(path));

    private static RejectedEdit Edited(string token, params FileService.TextEdit[] edits) =>
        new(token, Root, "edit_text", Array.ConvertAll(edits, static edit => edit.Path ?? string.Empty), [], [], null, [], Edits: edits);

    private static RejectedEdit Written(string token, string path, string content) =>
        new(token, Root, "write_text", [path], [content], [], null, []);
}

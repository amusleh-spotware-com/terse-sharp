using System.Globalization;
using System.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class WorkspaceSyncTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "terse-sync-root");

    [Theory]
    [InlineData("src/App/Order.cs", ChangeKind.Code)]
    [InlineData("src/App/App.csproj", ChangeKind.Project)]
    [InlineData("Directory.Build.props", ChangeKind.Project)]
    [InlineData("Directory.Packages.props", ChangeKind.Project)]
    [InlineData("build/Custom.targets", ChangeKind.Project)]
    [InlineData("App.slnx", ChangeKind.Project)]
    [InlineData("App.sln", ChangeKind.Project)]
    [InlineData("App.slnf", ChangeKind.Project)]
    [InlineData("global.json", ChangeKind.Project)]
    [InlineData(".editorconfig", ChangeKind.Project)]
    [InlineData("Views/Main.xaml", ChangeKind.Xaml)]
    [InlineData("Views/Main.axaml", ChangeKind.Xaml)]
    [InlineData("Views/Main.paml", ChangeKind.Xaml)]
    [InlineData("Strings.resx", ChangeKind.Resx)]
    [InlineData("Strings.resw", ChangeKind.Resx)]
    [InlineData("Pages/Index.cshtml", ChangeKind.Razor)]
    [InlineData("Components/Home.razor", ChangeKind.Razor)]
    public void Classify_ForAKnownExtension_ReturnsItsKind(string path, ChangeKind expected) =>
        Assert.Equal(expected, WorkspaceSync.Classify(path));

    [Theory]
    [InlineData("notes.md")]
    [InlineData("assets/logo.png")]
    [InlineData("scripts/build.csx")]
    [InlineData("docs/diagram.svg")]
    public void Classify_ForAFileNoTerseSharpToolAnswersFor_ReturnsNull(string path) =>
        Assert.Null(WorkspaceSync.Classify(path));

    [Theory]
    [InlineData("obj/Debug/net10.0/Generated.cs")]
    [InlineData("bin/Release/App.csproj")]
    [InlineData(".git/index.lock")]
    [InlineData("artifacts/Order.cs")]
    [InlineData("TestResults/run.xaml")]
    [InlineData(".vs/App.csproj")]
    [InlineData(".idea/Order.cs")]
    [InlineData("node_modules/pack/App.csproj")]
    [InlineData("src/Order.cs.terse-1234.tmp")]
    [InlineData("src/.#Order.cs")]
    [InlineData("src/~$Order.cs")]
    [InlineData("src/Order.cs.orig")]
    [InlineData("src/Order.cs.swp")]
    public void Notice_ForAnIgnoredPath_EnqueuesNothing(string relative)
    {
        var sync = new WorkspaceSync(Root, default);

        sync.Notice(Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar)));

        Assert.Equal(0, sync.PendingCount);
        Assert.False(sync.Reloading);
    }

    [Fact]
    public void Notice_ForTheSamePathManyTimes_EnqueuesItOnce()
    {
        var sync = new WorkspaceSync(Root, default);

        for (var index = 0; index < 100; index++)
            sync.Notice(Path.Combine(Root, "src", "Order.cs"));

        Assert.Equal(1, sync.PendingCount);
    }

    [Fact]
    public void Notice_BeyondThePendingCap_EscalatesToAFullReload()
    {
        var sync = new WorkspaceSync(Root, default);

        for (var index = 0; index <= WorkspaceSync.PendingCap; index++)
            sync.Notice(Path.Combine(Root, "src", Named(index)));

        Assert.True(sync.Reloading);
        Assert.Equal(WorkspaceSync.PendingCap, sync.PendingCount);
    }

    [Fact]
    public async Task SyncAsync_WithNothingPending_BumpsNoGeneration()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(new WorkspaceGenerations(0, 0, 0, 0), loaded.Sync.Generations);
    }

    [Fact]
    public async Task SyncAsync_ForATouchedFileWhoseContentIsUnchanged_BumpsNoGeneration()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await loaded.MaterialiseAsync(TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(loaded.Files.OrderServicePath, DateTime.UtcNow.AddSeconds(1));
        loaded.Sync.Notice(loaded.Files.OrderServicePath);

        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(new WorkspaceGenerations(0, 0, 0, 0), loaded.Sync.Generations);
        Assert.Equal(0, loaded.Sync.PendingCount);
    }

    [Fact]
    public async Task SyncAsync_ForAnExternalEdit_RefreshesTheDocumentAndBumpsCodeOnly()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await loaded.MaterialiseAsync(TestContext.Current.CancellationToken);
        await AppendAsync(loaded.Files.OrderServicePath, "// ExternallyAdded\n");
        loaded.Sync.Notice(loaded.Files.OrderServicePath);

        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(new WorkspaceGenerations(1, 0, 0, 0), loaded.Sync.Generations);
        Assert.Contains("ExternallyAdded", await TextOfAsync(loaded), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SyncAsync_ForAnExternalEdit_LeavesTheFileOnDiskByteIdentical()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await loaded.MaterialiseAsync(TestContext.Current.CancellationToken);

        var written = new UTF8Encoding(false).GetBytes("namespace Fixture.Trading;\n\npublic sealed class Awkward\n{\n}\n");

        await File.WriteAllBytesAsync(AwkwardPath(loaded), written, TestContext.Current.CancellationToken);
        loaded.Sync.Notice(AwkwardPath(loaded));

        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(written, await File.ReadAllBytesAsync(AwkwardPath(loaded), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SyncAsync_ForASaveWhoseEventHasNotArrived_ReadsItWithoutAPathHintAndOnlyOnce()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await loaded.MaterialiseAsync(TestContext.Current.CancellationToken);
        loaded.Sync.Watching();
        await AppendAsync(loaded.Files.OrderServicePath, "// CaughtBeforeItsEvent\n");

        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(1, loaded.Sync.Events);
        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));

        var settled = loaded.Sync.Events;

        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(settled, loaded.Sync.Events);
        Assert.Equal(1, loaded.Sync.Generation(ChangeKind.Code));
        Assert.Contains("CaughtBeforeItsEvent", await TextOfAsync(loaded), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SyncAsync_WithAPathHintAndNoNotice_StillCatchesTheChange()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await loaded.MaterialiseAsync(TestContext.Current.CancellationToken);
        await AppendAsync(loaded.Files.OrderServicePath, "// CaughtByTheStampCheck\n");

        Assert.False(await loaded.SyncAsync(loaded.Files.OrderServicePath, TestContext.Current.CancellationToken));
        Assert.Equal(1, loaded.Sync.Generation(ChangeKind.Code));
        Assert.Contains("CaughtByTheStampCheck", await TextOfAsync(loaded), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SyncAsync_ForABurstAcrossKinds_BumpsEachKindExactlyOnce()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await loaded.MaterialiseAsync(TestContext.Current.CancellationToken);
        await AppendAsync(loaded.Files.OrderServicePath, "// Burst\n");

        for (var index = 0; index < 50; index++)
            NoticeBurst(loaded);

        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(new WorkspaceGenerations(1, 0, 1, 1), loaded.Sync.Generations);
        Assert.Equal(0, loaded.Sync.PendingCount);
    }

    [Fact]
    public async Task SyncAsync_ForANewSourceFileUnderAProject_AsksForAFullReload()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var added = Path.Combine(loaded.Files.ProjectDirectory, "AddedType.cs");

        await File.WriteAllTextAsync(added, "namespace Fixture.Trading;\n", TestContext.Current.CancellationToken);
        loaded.Sync.Notice(added);

        Assert.True(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SyncAsync_WithAPathHintForANewFileAndNoNotice_AsksForAFullReload()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var added = Path.Combine(loaded.Files.ProjectDirectory, "AddedType.cs");

        await File.WriteAllTextAsync(added, "namespace Fixture.Trading;\n", TestContext.Current.CancellationToken);

        Assert.True(await loaded.SyncAsync(added, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SyncAsync_ForASourceFileOutsideEveryProject_AsksForNoReload()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var stray = Path.Combine(loaded.Files.Root, "scratch", "Stray.cs");

        Directory.CreateDirectory(Path.GetDirectoryName(stray)!);
        await File.WriteAllTextAsync(stray, "namespace Scratch;\n", TestContext.Current.CancellationToken);
        loaded.Sync.Notice(stray);

        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(new WorkspaceGenerations(0, 0, 0, 0), loaded.Sync.Generations);
    }

    [Fact]
    public async Task SyncAsync_ForADeletedDocument_AsksForAFullReload()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        File.Delete(AwkwardPath(loaded));
        loaded.Sync.Notice(AwkwardPath(loaded));

        Assert.True(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SyncAsync_ForADeletedFileAnInterruptedAddLeftInTheWorkspace_AsksForAFullReload()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var path = Path.Combine(loaded.Files.ProjectDirectory, "Interrupted.cs");

        loaded.Sync.Notice(path);
        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));

        var project = loaded.Workspace.Solution.Projects.First(candidate => candidate.FilePath == loaded.Files.ProjectPath);
        var added = project.AddDocument("Interrupted.cs", "namespace Fixture; public sealed class Interrupted;", filePath: path).Project.Solution;

        Assert.True(await loaded.Workspace.AdoptAsync(added, TestContext.Current.CancellationToken));
        Assert.True(File.Exists(path));

        File.Delete(path);
        loaded.Sync.Notice(path);

        Assert.True(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SyncAsync_AfterAnApplyThatThrewHalfway_NoticesTheDeletedFileWithoutAnyFileEvent()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var landed = Path.Combine(loaded.Files.ProjectDirectory, "Landed.cs");
        var blocked = Path.Combine(loaded.Files.ProjectDirectory, "Blocked.cs");

        loaded.Sync.Notice(landed);
        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
        Directory.CreateDirectory(blocked);

        var project = loaded.Workspace.Solution.Projects.First(candidate => candidate.FilePath == loaded.Files.ProjectPath);
        var added = project
            .AddDocument("Landed.cs", "namespace Fixture; public sealed class Landed;", filePath: landed).Project
            .AddDocument("Blocked.cs", "namespace Fixture; public sealed class Blocked;", filePath: blocked).Project.Solution;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => loaded.Workspace.AdoptAsync(added, TestContext.Current.CancellationToken));
        Assert.NotEmpty(loaded.Workspace.Solution.GetDocumentIdsWithFilePath(landed));
        Assert.True(File.Exists(landed));

        File.Delete(landed);

        Assert.True(await loaded.SyncAsync(landed, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SyncAsync_ForAProjectFileChange_AsksForAFullReload()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await File.WriteAllTextAsync(
            loaded.Files.ProjectPath,
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <RootNamespace>Renamed</RootNamespace>\n  </PropertyGroup>\n</Project>\n",
            TestContext.Current.CancellationToken);
        loaded.Sync.Notice(loaded.Files.ProjectPath);

        Assert.True(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));

        await loaded.ReloadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new WorkspaceGenerations(1, 1, 0, 0), loaded.Sync.Generations with { Files = 0 });
    }

    [Fact]
    public async Task SyncAsync_ForAMarkupChange_BumpsXamlWithoutTouchingCode()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        loaded.Sync.Notice(Path.Combine(loaded.Files.ProjectDirectory, "Views", "OrderView.xaml"));

        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(new WorkspaceGenerations(0, 0, 1, 0), loaded.Sync.Generations);
    }

    [Fact]
    public async Task SyncAsync_ForAResourceChange_BumpsResxWithoutTouchingCode()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        loaded.Sync.Notice(Path.Combine(loaded.Files.ProjectDirectory, "Strings.resx"));

        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(new WorkspaceGenerations(0, 0, 0, 1), loaded.Sync.Generations);
    }

    [Fact]
    public async Task ReloadAsync_CarriesTheCountersForwardAndBumpsOnlyCodeAndProject()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await loaded.MaterialiseAsync(TestContext.Current.CancellationToken);
        await AppendAsync(loaded.Files.OrderServicePath, "// BeforeTheReload\n");
        loaded.Sync.Notice(loaded.Files.OrderServicePath);
        await loaded.SyncAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal(new WorkspaceGenerations(1, 0, 0, 0), loaded.Sync.Generations with { Files = 0 });

        await loaded.ReloadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new WorkspaceGenerations(2, 1, 0, 0), loaded.Sync.Generations with { Files = 0 });
    }

    [Fact]
    public async Task WatchState_WhenTheWatcherIsDisabled_IsOff()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        Assert.Equal(WatchState.Off, loaded.Sync.State);
        Assert.Equal(0, loaded.Sync.Gaps);
    }

    private static void NoticeBurst(TemporaryWorkspace loaded)
    {
        loaded.Sync.Notice(loaded.Files.OrderServicePath);
        loaded.Sync.Notice(Path.Combine(loaded.Files.ProjectDirectory, "Views", "OrderView.xaml"));
        loaded.Sync.Notice(Path.Combine(loaded.Files.ProjectDirectory, "Strings.resx"));
    }

    private static string AwkwardPath(TemporaryWorkspace loaded) =>
        Path.Combine(loaded.Files.ProjectDirectory, "Awkward.cs");

    private static Task<string> TextOfAsync(TemporaryWorkspace loaded) =>
    TextOfAsync(loaded, "OrderService.cs");

    private static async Task<string> TextOfAsync(TemporaryWorkspace loaded, string name)
    {
        var text = await loaded.Document(name).GetTextAsync(TestContext.Current.CancellationToken);

        return text.ToString();
    }

    private static async Task AppendAsync(string path, string addition)
    {
        var existing = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

        await File.WriteAllTextAsync(path, existing + addition, TestContext.Current.CancellationToken);
    }

    private static string Named(int index) =>
        "Type" + index.ToString(CultureInfo.InvariantCulture) + ".cs";

    private const int DrainRaceRounds = 40;

    private const int RaceAttempts = 200;
    [Fact]
    public async Task SyncAsync_ForAWriteLandingDuringTheDrain_StillAbsorbsItOnTheNextSync()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        await loaded.MaterialiseAsync(TestContext.Current.CancellationToken);
        for (var round = 0; round < DrainRaceRounds; round++)
        {
            await AppendAsync(loaded.Files.OrderServicePath, Marker("Drained", round));
            loaded.Sync.Notice(loaded.Files.OrderServicePath);
            var draining = Task.Run(
                () => loaded.SyncAsync(null, TestContext.Current.CancellationToken),
                TestContext.Current.CancellationToken);
            await RaceAsync(loaded.Files.OrderServicePath, Marker("Raced", round));
            await DrainedAsync(draining);
            loaded.Sync.Notice(loaded.Files.OrderServicePath);
            await loaded.SyncAsync(null, TestContext.Current.CancellationToken);
            var disk = await File.ReadAllTextAsync(loaded.Files.OrderServicePath, TestContext.Current.CancellationToken);
            Assert.Equal(disk, await TextOfAsync(loaded));
        }
    }
    private static async Task RaceAsync(string path, string addition)
    {
        for (var attempt = 0; attempt < RaceAttempts - 1; attempt++)
        {
            try
            {
                await AppendAsync(path, addition);
                return;
            }
            catch (IOException)
            {
            }
        }

        await AppendAsync(path, addition);
    }
    private static async Task DrainedAsync(Task<bool> draining)
    {
        try
        {
            await draining;
        }
        catch (IOException)
        {
        }
    }

    private static readonly string[] Absorbable =
        ["OrderService.cs", "Order.cs", "OrderBook.cs", "OrderRouter.cs", "Reconciler.cs"];

    [Fact]
    public async Task SyncAsync_WhenOneFileDeniesTheRead_AbsorbsTheRestAndRequeuesIt()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        await loaded.MaterialiseAsync(TestContext.Current.CancellationToken);
        foreach (var blocked in Absorbable)
        {
            var marker = Marker("AbsorbedDespiteTheLock", Array.IndexOf(Absorbable, blocked));
            await NoticeAllAsync(loaded, marker);
            using (new FileStream(Sourced(loaded, blocked), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                await loaded.SyncAsync(null, TestContext.Current.CancellationToken);
                foreach (var name in Absorbable.Where(name => name != blocked))
                    Assert.Contains(marker, await TextOfAsync(loaded, name), StringComparison.Ordinal);

                Assert.DoesNotContain(marker, await TextOfAsync(loaded, blocked), StringComparison.Ordinal);
            }

            await loaded.SyncAsync(null, TestContext.Current.CancellationToken);
            Assert.Contains(marker, await TextOfAsync(loaded, blocked), StringComparison.Ordinal);
        }
    }

    private static string Sourced(TemporaryWorkspace loaded, string name) =>
        Path.Combine(loaded.Files.ProjectDirectory, name);

    private static async Task NoticeAllAsync(TemporaryWorkspace loaded, string marker)
    {
        foreach (var name in Absorbable)
        {
            await AppendAsync(Sourced(loaded, name), marker);
            loaded.Sync.Notice(Sourced(loaded, name));
        }
    }
    private static string Marker(string kind, int round) =>
        string.Create(CultureInfo.InvariantCulture, $"// {kind}{round}\n");

    [Fact]
    public async Task SyncAsync_ForAnExternalEditBeforeTheTextIsMaterialised_StillBumpsCode()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        await AppendAsync(loaded.Files.OrderServicePath, Marker("NeverMaterialised", 0));
        loaded.Sync.Notice(loaded.Files.OrderServicePath);
        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(new WorkspaceGenerations(1, 0, 0, 0), loaded.Sync.Generations);
        Assert.Contains(Marker("NeverMaterialised", 0), await TextOfAsync(loaded), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SyncAsync_ForAnExternalEditBeforeTheTextIsMaterialised_NeverRewritesTheFile()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        await AppendAsync(loaded.Files.OrderServicePath, Marker("UnmaterialisedTouch", 0));
        var written = File.GetLastWriteTimeUtc(loaded.Files.OrderServicePath);
        loaded.Sync.Notice(loaded.Files.OrderServicePath);
        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(written, File.GetLastWriteTimeUtc(loaded.Files.OrderServicePath));
    }

    [Fact]
    public void Notice_CountsAnInPlaceEditTheClassifierCannotMap()
    {
        using var sync = new WorkspaceSync(Path.GetTempPath(), default);
        var before = sync.Events;

        sync.Notice(Path.Combine(Path.GetTempPath(), "notes.md"));

        Assert.Equal(before + 1, sync.Events);
        Assert.Equal(0, sync.PendingCount);

        sync.Notice(Path.Combine(Path.GetTempPath(), "bin", "skipped.md"));

        Assert.Equal(before + 1, sync.Events);
    }

    [Fact]
    public async Task AbsorbAsync_WhenTheFileMovedOnBeforeTheApply_NeverWritesTheOlderText()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        await loaded.MaterialiseAsync(TestContext.Current.CancellationToken);
        var path = loaded.Files.OrderServicePath;
        var id = loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path)[0];
        var original = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        var updated = loaded.Workspace.Solution.WithDocumentText(id, Microsoft.CodeAnalysis.Text.SourceText.From(original + "// absorbed\n"));
        var newer = original + "// newer\n";

        await File.WriteAllTextAsync(path, newer, TestContext.Current.CancellationToken);

        Assert.False(await loaded.Workspace.AbsorbAsync(loaded.Workspace.Solution, updated, static () => false, TestContext.Current.CancellationToken));
        Assert.Equal(newer, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AbsorbAsync_WhenTheFileIsStillCurrent_AdoptsTheAbsorbedText()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        await loaded.MaterialiseAsync(TestContext.Current.CancellationToken);
        var path = loaded.Files.OrderServicePath;
        var id = loaded.Workspace.Solution.GetDocumentIdsWithFilePath(path)[0];
        var absorbed = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken) + "// absorbed\n";

        Assert.True(await loaded.Workspace.AbsorbAsync(
            loaded.Workspace.Solution,
            loaded.Workspace.Solution.WithDocumentText(id, Microsoft.CodeAnalysis.Text.SourceText.From(absorbed)),
            static () => true,
            TestContext.Current.CancellationToken));
        Assert.Equal(absorbed, (await loaded.Workspace.Solution.GetDocument(id)!.GetTextAsync(TestContext.Current.CancellationToken)).ToString());
    }

    [Fact]
    public async Task SyncAsync_WhenTheFileMovesBetweenTheAbsorbAndTheApply_KeepsTheNewerTextAndAbsorbsItNext()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        await loaded.MaterialiseAsync(TestContext.Current.CancellationToken);
        var path = loaded.Files.OrderServicePath;
        var original = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        var newer = original + "// newer than the absorbed text\n";

        await File.WriteAllTextAsync(path, original + "// external\n", TestContext.Current.CancellationToken);
        loaded.Sync.Notice(path);
        loaded.Workspace.BeforeApply = () => File.WriteAllTextAsync(path, newer, TestContext.Current.CancellationToken);
        await loaded.SyncAsync(null, TestContext.Current.CancellationToken);
        loaded.Workspace.BeforeApply = null;

        Assert.Equal(newer, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));

        loaded.Sync.Notice(path);
        await loaded.SyncAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal(newer, await TextOfAsync(loaded));
    }

    [Theory]
    [InlineData(".terse.json")]
    [InlineData("src/App/.terse.json")]
    public void Classify_ForATerseConfigFile_ReturnsFilesSoAnInPlaceEditMovesTheRunStamp(string path) =>
            Assert.Equal(ChangeKind.Files, WorkspaceSync.Classify(path));

    [Fact]
    public async Task SyncAsync_ForAnAdditionalFileAnAnalyzerReads_AsksForAFullReload()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var banned = Path.Combine(loaded.Files.ProjectDirectory, "BannedSymbols.txt");
        var noted = Path.Combine(loaded.Files.ProjectDirectory, "Notes.txt");
        await File.WriteAllTextAsync(banned, "T:System.Net.WebClient;no\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(loaded.Files.ProjectPath, "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><AdditionalFiles Include=\"BannedSymbols.txt\" /></ItemGroup></Project>", TestContext.Current.CancellationToken);
        await loaded.ReloadAsync(TestContext.Current.CancellationToken);

        await File.WriteAllTextAsync(noted, "nothing reads this", TestContext.Current.CancellationToken);
        loaded.Sync.Notice(noted);

        Assert.False(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));

        await File.WriteAllTextAsync(banned, "T:System.Net.HttpWebRequest;no\n", TestContext.Current.CancellationToken);
        loaded.Sync.Notice(banned);

        Assert.True(await loaded.SyncAsync(null, TestContext.Current.CancellationToken));
    }
}

using System.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class SearchStalenessTests : IDisposable
{
    private const string Known = "known.txt";
    private const string Other = "other.txt";
    private const string Before = "alpha beta gamma";
    private const string After = "alpha NEEDLE mma";
    private const string Found = "1 matches";
    private const string Absent = "0 matches";

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("terse-sketch-");
    private readonly SketchedTree tree;

    public SearchStalenessTests()
    {
        File.WriteAllText(Full(Known), Before);
        File.WriteAllText(Full(Other), "nothing here");
        tree = new SketchedTree(directory.FullName);
    }

    public void Dispose()
    {
        tree.Dispose();
        directory.Delete(recursive: true);
    }

    [Fact]
    public async Task Search_AfterEveryKindOfChangeNobodyReported_ReadsTheFileAsItIsNow()
    {
        await tree.SketchedAsync(Known, Other);
        await FoundAsync(Absent);

        await File.WriteAllTextAsync(Full(Known), Before + " NEEDLE", TestContext.Current.CancellationToken);
        await FoundAsync(Found);

        await tree.SketchedAsync(Known);
        File.Delete(Full(Known));
        await FoundAsync(Absent);

        await File.WriteAllTextAsync(Full(Known), After, TestContext.Current.CancellationToken);
        await FoundAsync(Found);

        await tree.SketchedAsync(Other);
        File.Move(Full(Known), Full(Other), overwrite: true);
        await FoundAsync(Found);
    }

    [Fact]
    public async Task Search_AfterAChangeOfTheSameLengthWithTheTimePutBack_ReadsTheFileAsItIsNow()
    {
        await tree.SketchedAsync(Known);

        var written = File.GetLastWriteTimeUtc(Full(Known));

        await File.WriteAllTextAsync(Full(Known), After, TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(Full(Known), written);

        if (!OperatingSystem.IsWindows())
            tree.Sync.Notice(Full(Known));

        Assert.Equal(Before.Length, After.Length);
        await FoundAsync(Found);
    }

    [Fact]
    public async Task Search_OfSourceTheJournalHolds_ReadsEveryChangeOfIt()
    {
        const string Source = "Known.cs";

        if (!JournalSupport.IsAvailable || VolumeJournal.Of(directory.FullName) is null)
            Assert.Skip("this volume keeps no change journal");

        await File.WriteAllTextAsync(Full(Source), Before, TestContext.Current.CancellationToken);
        tree.Indexes.Noticed(Full(Source));

        foreach (var (text, expected) in new List<(string, string)> { (After, Found), (Before, Absent), (After, Found) })
        {
            await tree.SketchedAsync(Source);
            await tree.SearchAsync("no such text");
            await tree.SearchAsync("no such text");

            Assert.True(tree.Sketch(Source)?.IsHeldBy(tree.Indexes.Watch()));

            var written = File.GetLastWriteTimeUtc(Full(Source));

            await File.WriteAllTextAsync(Full(Source), text, TestContext.Current.CancellationToken);
            File.SetLastWriteTimeUtc(Full(Source), written);

            await FoundAsync(expected);
        }

        await tree.SketchedAsync(Source);
        await tree.SearchAsync("no such text");
        File.Delete(Full(Source));

        await FoundAsync(Absent);
    }

    [Fact]
    public async Task Search_AfterAFileAppearedOrWasRenamed_FollowsIt()
    {
        await tree.SketchedAsync(Known, Other);
        await File.WriteAllTextAsync(Full("added.txt"), After, TestContext.Current.CancellationToken);
        tree.Indexes.Noticed(Full("added.txt"));

        Assert.Contains("added.txt:1", await tree.SearchAsync("NEEDLE"), StringComparison.Ordinal);

        File.Move(Full("added.txt"), Full("renamed.txt"));
        tree.Sync.Touched(Full("renamed.txt"));

        Assert.Contains("renamed.txt:1", await tree.SearchAsync("NEEDLE"), StringComparison.Ordinal);
        Assert.NotNull(tree.Sketch(Known));
    }

    [Fact]
    public async Task Notice_ForASketchedFile_ForgetsItsSketchAndNoOther()
    {
        await tree.SketchedAsync(Known, Other);
        tree.Sync.Notice(Full(Known));

        Assert.Null(tree.Sketch(Known));
        Assert.NotNull(tree.Sketch(Other));
    }

    [Fact]
    public async Task Touched_ForADirectoryThatAppeared_ForgetsEverySketch()
    {
        await tree.SketchedAsync(Known, Other);
        Directory.CreateDirectory(Full("moved"));
        tree.Sync.Touched(Full("moved"));

        Assert.Null(tree.Sketch(Known));
        Assert.Null(tree.Sketch(Other));
    }

    [Fact]
    public async Task Search_WithTheWatcherOff_TrustsNoSketch()
    {
        await tree.SketchedAsync(Known);
        tree.Sync.Off();

        Assert.False(tree.Indexes.ProvesContent);
        Assert.Null(tree.Slot(Known));
        await FoundAsync(Absent);

        await File.WriteAllTextAsync(Full(Known), After, TestContext.Current.CancellationToken);
        await FoundAsync(Found);
    }

    [Fact]
    public async Task Search_OverAFileWrittenAMomentAgo_DrawsNoSketchOfIt()
    {
        await File.WriteAllTextAsync(Full("fresh.txt"), Before, TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(Full("fresh.txt"), File.GetLastWriteTimeUtc(Full("fresh.txt")).AddMinutes(1));
        tree.Indexes.Noticed(Full("fresh.txt"));
        await FoundAsync(Absent);

        Assert.NotNull(tree.Slot("fresh.txt"));
        Assert.Null(tree.Sketch("fresh.txt"));
    }

    [Fact]
    public async Task ProvesAbsence_ForASketchedFile_HoldsOnlyForTextItCannotHold()
    {
        await tree.SketchedAsync(Known);

        var slot = tree.Slot(Known);

        Assert.True(slot?.ProvesAbsence(Full(Known), Need("NEEDLE")));
        Assert.False(slot?.ProvesAbsence(Full(Known), Need("beta")));

        await File.WriteAllTextAsync(Full(Known), Before + "!", TestContext.Current.CancellationToken);

        Assert.False(slot?.ProvesAbsence(Full(Known), Need("NEEDLE")));
        Assert.Null(tree.Sketch(Known));
    }

    [Fact]
    public void Publish_OfASketchDrawnBeforeAChange_IsNeverServed()
    {
        var slot = new ContentSlot();
        var ticket = new SketchTicket(slot, slot.Version, FileProof.Of(Full(Known)));

        slot.Forget();
        ticket.Drawn(Encoding.UTF8.GetBytes(Before));

        Assert.Null(slot.Current);
    }

    [Fact]
    public async Task Search_OverEveryEncoding_AnswersTheSameWithAndWithoutSketches()
    {
        var wide = new string('x', 200_000) + "\nNEEDLE \u00E9\n" + new string('y', 200_000);

        await WriteAsync("utf16le.txt", Encoding.Unicode, After);
        await WriteAsync("utf16be.txt", Encoding.BigEndianUnicode, After);
        await WriteAsync("utf8bom.txt", new UTF8Encoding(true), After);
        await WriteAsync("latin.txt", Encoding.Latin1, "caf\u00E9 NEEDLE");
        await WriteAsync("large.txt", new UTF8Encoding(false), wide);
        await WriteAsync("binary.txt", new UTF8Encoding(false), "NEEDLE\0");
        await WriteAsync("edge.txt", new UTF8Encoding(false), new string('z', 65_533) + "NEEDLE" + new string('z', 90_000));
        tree.Sync.Touched(Full("edge.txt"));
        await tree.SketchedAsync("utf8bom.txt", "latin.txt", "large.txt", "binary.txt", "edge.txt");

        foreach (var request in new[] { Literal("NEEDLE"), Literal("NEEDLE \u00E9"), Literal("caf\uFFFD"), Literal("zN"), Expression("NEEDLE \\S"), Expression("(?i)needle"), Expression("caf. NEEDLE"), Expression("xx\\s+NEEDLE") })
            Assert.Equal(await TextSearchService.SearchUnderAsync(directory.FullName, request, TestContext.Current.CancellationToken), await tree.SearchAsync(request));

        Assert.StartsWith("6 matches", await tree.SearchAsync("NEEDLE"), StringComparison.Ordinal);
        Assert.StartsWith(Found, await tree.SearchAsync("zNEEDLEz"), StringComparison.Ordinal);
        Assert.Null(tree.Sketch("utf16le.txt"));
    }

    private static TextSearchRequest Literal(string text) => new([text], "*", Regex: false, MaxResults: 100);

    private static TextSearchRequest Expression(string text) => new([text], "*", Regex: true, MaxResults: 100);

    private static SearchNeed Need(string literal) => SearchNeed.Of([literal], regex: false);

    private async Task FoundAsync(string expected) =>
        Assert.StartsWith(expected, await tree.SearchAsync("NEEDLE"), StringComparison.Ordinal);

    private Task WriteAsync(string name, Encoding encoding, string text) =>
        File.WriteAllTextAsync(Full(name), text, encoding, TestContext.Current.CancellationToken);

    private string Full(string name) => Path.Combine(directory.FullName, name);
}

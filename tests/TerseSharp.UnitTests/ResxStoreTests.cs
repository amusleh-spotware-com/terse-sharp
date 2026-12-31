using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ResxStoreTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("terse-resx-store-");
    private readonly SketchedTree tree;

    public ResxStoreTests()
    {
        Write("Strings.resx", ("Alpha", "First {0}"), ("Beta", "Second"));
        Write("Strings.de.resx", ("Alpha", "Erste {0}"), ("Beta", "Zweite"));
        tree = new SketchedTree(directory.FullName);
    }

    public void Dispose()
    {
        tree.Dispose();
        directory.Delete(recursive: true);
    }

    [Fact]
    public async Task Of_AnUnchangedFile_ReadsItOnce()
    {
        await SettledAsync();

        var cache = new ResxEntryCache();
        var first = cache.Of(Full("Strings.resx"));

        Assert.Same(first, cache.Of(Full("Strings.resx")));
        Assert.Equal(1, cache.Reads);
    }

    [Fact]
    public void Of_AFileWrittenAMomentAgo_KeepsNothingOfIt()
    {
        var cache = new ResxEntryCache();

        Write("Strings.resx", ("Alpha", "First"));
        File.SetLastWriteTimeUtc(Full("Strings.resx"), new DateTime(2100, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        cache.Of(Full("Strings.resx"));
        cache.Of(Full("Strings.resx"));

        Assert.Equal(2, cache.Reads);
    }

    [Fact]
    public async Task Of_AFileAnotherProgramHolds_KeepsNothingAndReadsItOnceItIsFree()
    {
        await SettledAsync();

        var cache = new ResxEntryCache();

        await using (new FileStream(Full("Strings.resx"), FileMode.Open, FileAccess.Read, FileShare.None, 0, FileOptions.Asynchronous))
            Assert.False(cache.Of(Full("Strings.resx")).IsRead);

        Assert.True(cache.Of(Full("Strings.resx")).IsRead);
    }

    [Fact]
    public async Task Facts_OfFilesTheCacheDropped_AreNotKeptAlive()
    {
        await SettledAsync();

        var store = new ResxStore();
        var held = Asked(store);

        store.Entries.Forget(Full("Strings.resx"));
        store.Entries.Forget(Full("Strings.de.resx"));

        for (var round = 0; round < 10 && IsAlive(held); round++)
            GC.Collect();

        Assert.False(IsAlive(held));
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool IsAlive(WeakReference<ResxEntries> held) => held.TryGetTarget(out _);

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private WeakReference<ResxEntries> Asked(ResxStore store)
    {
        var facts = store.Facts([.. tree.Indexes.Resx().Families]);

        Assert.Equal(2, store.Names([facts[0].Neutral]));
        Assert.NotNull(facts[0].Findings());

        return new(facts[0].Neutral);
    }

    [Fact]
    public void Shared_AfterMoreTextThanThePoolHolds_ForgetsWhatItHeld()
    {
        var pool = new TextPool();
        var first = pool.Shared("first");

        Assert.Same(first, pool.Shared("first".AsSpan()));

        for (var index = 0; index < 90; index++)
            pool.Shared(new string((char)('a' + (index % 26)), 100_000 + index));

        Assert.NotSame(first, pool.Shared("first"));
    }

    [Fact]
    public async Task Of_AChangedAForgottenOrADeletedFile_ReadsItAgain()
    {
        await SettledAsync();

        var cache = new ResxEntryCache();
        var first = cache.Of(Full("Strings.resx"));

        cache.Forget(Full("Strings.resx"));

        Assert.NotSame(first, cache.Of(Full("Strings.resx")));
        Assert.Equal(2, cache.Reads);

        Write("Strings.resx", ("Alpha", "First {0}"), ("Bets", "Second"));

        Assert.Equal(["Alpha", "Bets"], cache.Of(Full("Strings.resx")).All.Select(entry => entry.Name));

        File.Delete(Full("Strings.resx"));

        Assert.False(cache.Of(Full("Strings.resx")).IsRead);
    }

    [Fact]
    public async Task Of_MoreThanItsBytes_KeepsWhatWasUsedLast()
    {
        await SettledAsync();

        var cache = new ResxEntryCache(new FileInfo(Full("Strings.resx")).Length + 10);

        cache.Of(Full("Strings.resx"));

        var kept = cache.Of(Full("Strings.de.resx"));

        Assert.Same(kept, cache.Of(Full("Strings.de.resx")));
        Assert.Equal(2, cache.Reads);

        cache.Of(Full("Strings.resx"));

        Assert.Equal(3, cache.Reads);
    }

    [Fact]
    public void Of_ManyFiles_SharesTheNamesBetweenThem()
    {
        var read = new ResxEntryCache().Of([Full("Strings.resx"), Full("Strings.de.resx")], TestContext.Current.CancellationToken);

        Assert.Same(read[0].All[0].Name, read[1].All[0].Name);
    }

    [Fact]
    public async Task Findings_OfUnchangedFiles_AreFoundOnce()
    {
        await File.WriteAllTextAsync(Full("Strings.Designer.cs"), "string Alpha;", TestContext.Current.CancellationToken);
        await SettledAsync();

        var index = tree.Indexes.Resx();

        Assert.Same(index.Facts([.. index.Families])[0].Findings(), index.Facts([.. index.Families])[0].Findings());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Findings_AfterEveryKindOfChange_AnswerForTheFilesAsTheyAreNow(bool isWatched)
    {
        await SettledAsync();

        if (!isWatched)
            tree.Sync.Off();

        Assert.Empty(Findings());
        Assert.Empty(Findings());

        Write("Strings.de.resx", ("Alpha", "Erste {1}"), ("Gamma", "Zweite"));
        Assert.Equal(["RESX002 Alpha", "RESX001 Beta", "RESX005 Gamma"], Findings());

        Write("Strings.fr.resx", ("Alpha", ""), ("Beta", " x"));
        tree.Sync.Bumped(ChangeKind.Resx);
        tree.Sync.Touched(Full("Strings.fr.resx"));
        Assert.Equal(["RESX007 Beta", "RESX002 Alpha", "RESX001 Beta", "RESX005 Gamma", "RESX002 Alpha"], Findings());

        File.Delete(Full("Strings.de.resx"));
        tree.Sync.Bumped(ChangeKind.Resx);
        tree.Sync.Touched(Full("Strings.de.resx"));
        Assert.Equal(["RESX007 Beta", "RESX002 Alpha"], Findings());
    }

    [Fact]
    public void Findings_AfterTheDesignerChanged_AnswerForTheDesignerAsItIsNow()
    {
        File.WriteAllText(Full("Strings.Designer.cs"), "string Alpha; string Beta;");
        Assert.Empty(Findings());

        File.WriteAllText(Full("Strings.Designer.cs"), "string Alpha; string Bets;");
        Assert.Equal(["RESX009 Beta"], Findings());

        File.WriteAllText(Full("Strings.Designer.cs"), "string AlphaBeta2;");
        Assert.Empty(Findings());
    }

    [Fact]
    public void Findings_ForAKeyACultureDeclaresTwice_ReportTheDuplicateAndCompareTheFirst()
    {
        Write("Strings.de.resx", ("Alpha", "Erste {0}"), ("Beta", "Zweite"), ("Alpha", ""));

        Assert.Equal(["RESX004 Alpha"], Findings());
    }

    private async Task SettledAsync()
    {
        while (Directory.GetFiles(directory.FullName).Any(static file => !FileProof.Settled(file).IsProven))
            await Task.Delay(100, TestContext.Current.CancellationToken);
    }

    private string[] Findings()
    {
        var index = tree.Indexes.Resx();

        return [.. index.Families.SelectMany(family => ResxValidation.FindingsOf(index, family)).Select(static finding => finding.Code + " " + finding.Key)];
    }

    private void Write(string name, params ReadOnlySpan<(string Name, string Value)> entries)
    {
        var text = new System.Text.StringBuilder("<root>\n");

        foreach (var (key, value) in entries)
            text.Append("  <data name=\"").Append(key).Append("\"><value>").Append(value).Append("</value></data>\n");

        File.WriteAllText(Full(name), text.Append("</root>\n").ToString());
    }

    private string Full(string name) => Path.Combine(directory.FullName, name);
}

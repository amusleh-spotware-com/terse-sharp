using System.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class LookupSweepTests : IDisposable
{
    private const string Caller = "Caller.cs";

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("terse-lookup-");
    private readonly SketchedTree tree;

    public LookupSweepTests()
    {
        File.WriteAllText(Full(Caller), "var a = 1;");
        File.WriteAllText(Full("Composed.cs"), "Manager.GetString(\"Caption_\" + suffix);\r\nLocalizer[name];\rManager.GetString(\"Fixed\");");
        File.WriteAllText(Full("Strings.resx"), "GetString(name)");
        tree = new SketchedTree(directory.FullName);
    }

    public void Dispose()
    {
        tree.Dispose();
        directory.Delete(recursive: true);
    }

    [Fact]
    public async Task OfAsync_AfterEveryKindOfChange_AnswersForTheFilesAsTheyAreNow()
    {
        await tree.SketchedAsync(Caller, "Composed.cs");
        await AnswersAsync(2);
        await AnswersAsync(2);

        Assert.Equal(2, tree.Sketch("Composed.cs")?.Composed);

        await WriteAsync(Caller, "var a = GetString(b);\nvar c = Strings.Caption;");
        await AnswersAsync(3, "Caller.cs:2 member");

        await tree.SketchedAsync(Caller);
        await AnswersAsync(3, "Caller.cs:2 member");
        await AnswersAsync(3, "Caller.cs:2 member");

        await WriteAsync(Caller, "var a = getString(b);\nvar c = Strings.Captiom;");
        await AnswersAsync(2);

        await WriteAsync("Added.xaml", "<a x:Uid=\"Caption\"/>\n<b c=\"Caption\"/>");
        tree.Indexes.Noticed(Full("Added.xaml"));
        await AnswersAsync(2, "Added.xaml:1 x:Uid", "Added.xaml:2 literal");

        File.Delete(Full("Added.xaml"));
        await AnswersAsync(2);
    }

    [Fact]
    public async Task OfAsync_WithTheWatcherOff_ReadsEveryFileAgain()
    {
        await tree.SketchedAsync(Caller);
        await AnswersAsync(2);
        tree.Sync.Off();

        await WriteAsync(Caller, "var c = Strings.Caption;");
        await AnswersAsync(2, "Caller.cs:1 member");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FilesAsync_AfterEveryKindOfChange_NamesTheFilesThatHoldTheKeyNow(bool isWatched)
    {
        await tree.SketchedAsync(Caller, "Composed.cs");

        if (!isWatched)
            tree.Sync.Off();

        Assert.Equal([Full("Composed.cs")], await HoldersAsync("Fixed"));

        await WriteAsync(Caller, "Fixed");
        await File.WriteAllTextAsync(Full("Added.cs"), "Fixed", Encoding.Unicode, TestContext.Current.CancellationToken);
        tree.Indexes.Noticed(Full("Added.cs"));
        Assert.Equal([Full("Added.cs"), Full(Caller), Full("Composed.cs")], (await HoldersAsync("Fixed")).Order(StringComparer.Ordinal));

        await WriteAsync(Caller, "Other");
        File.Delete(Full("Added.cs"));
        tree.Indexes.Noticed(Full("Added.cs"));
        Assert.Equal([Full("Composed.cs")], await HoldersAsync("Fixed"));
        Assert.Equal(2, (await HoldersAsync("\u00e9")).Length);
    }

    private Task<string[]> HoldersAsync(string key) => KeyHolders.FilesAsync(tree.Indexes, key, TestContext.Current.CancellationToken);

    [Fact]
    public async Task OfAsync_OverEveryEncoding_ReadsAsAStreamReaderDoes()
    {
        foreach (var encoding in new[] { Encoding.Unicode, Encoding.BigEndianUnicode, Encoding.UTF32, new UTF8Encoding(true), new UTF32Encoding(true, true) })
            await File.WriteAllTextAsync(Full(encoding.CodePage + (encoding.Preamble.Length is 3 ? "b" : "") + ".cs"), "x\nGetString(\"Caption\" + é)", encoding, TestContext.Current.CancellationToken);

        await File.WriteAllBytesAsync(Full("latin.cs"), [0xE9, 0x0A, .. "\"Caption\"\0"u8], TestContext.Current.CancellationToken);
        tree.Sync.Touched(Full("latin.cs"));

        for (var round = 0; round < 3; round++)
        {
            var answer = await AnswerAsync();

            Assert.Equal(7, answer.Composed);
            Assert.Equal(6, answer.Usages.Count);
            Assert.All(answer.Usages, static usage => Assert.Equal(2, usage.Line));
            await tree.SketchedAsync(Encoding.UTF8.CodePage + "b.cs");
        }
    }

    [Fact]
    public async Task UnseenAsync_NamesWhatNoSourceMentions()
    {
        await WriteAsync(Caller, "Strings.Alpha; 9Beta; Gamma.Delta.Eta; éZeta; Theta-Iota; Kappa.9Lambda");
        await WriteAsync("Strings.Designer.cs", "Unseen");

        string[] names = ["Alpha", "Beta", "Gamma.Delta", "Gamma.Delta.Eta", "Delta.Eta", "Delta", "Zeta", "Theta-Iota", "Iota", "Lambda", "Unseen", "Alp"];

        Assert.Equal(
            ["Alp", "Delta.Eta", "Gamma.Delta", "Theta-Iota", "Unseen"],
            (await KeyTokens.UnseenAsync(PathIndex.Build(directory.FullName), names, TestContext.Current.CancellationToken)).Order(StringComparer.Ordinal));
    }

    private async Task AnswersAsync(int composed, params string[] usages)
    {
        var answer = await AnswerAsync();

        Assert.Equal(usages, answer.Usages.OrderBy(static usage => usage.Line).Select(static usage => $"{usage.Relative}:{usage.Line} {usage.Form}"));
        Assert.Equal(composed, answer.Composed);
    }

    private Task<LookupAnswer> AnswerAsync() =>
        LookupSweep.OfAsync(tree.Indexes, directory.FullName, new ResxLookup("Caption", new HashSet<string> { "Strings" }), TestContext.Current.CancellationToken);

    private Task WriteAsync(string name, string text) => File.WriteAllTextAsync(Full(name), text, TestContext.Current.CancellationToken);

    private string Full(string name) => Path.Combine(directory.FullName, name);
}

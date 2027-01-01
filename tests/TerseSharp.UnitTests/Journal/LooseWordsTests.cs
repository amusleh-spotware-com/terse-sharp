using System.Globalization;
using TerseSharp.Core;

namespace TerseSharp.UnitTests.Journal;

public sealed class LooseWordsTests : IDisposable
{
    private const int Files = 100;

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("terse-loose-");
    private readonly LooseWords words = new(new WordTable());
    private readonly string[] paths;

    public LooseWordsTests() => paths = [.. Enumerable.Range(0, Files).Select(Written)];

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public async Task NamingAsync_AfterNothingChanged_HoldsEveryFileWhereTheJournalProvesIt()
    {
        await SettledAsync();

        Assert.Equal([paths[7]], await NamingAsync("Name7"));
        Assert.Equal([paths[8]], await NamingAsync("Name8"));
        Assert.Equal(IsJournaled ? Files : 0, words.Held);
    }

    [Fact]
    public async Task NamingAsync_RightAfterEachWrite_AnswersFromTheNewText()
    {
        await SettledAsync();

        for (var round = 0; round < 500; round++)
        {
            var path = paths[round * 7 % Files];
            var name = string.Create(CultureInfo.InvariantCulture, $"Round{round}");

            await File.WriteAllTextAsync(path, "class " + name + " { }", TestContext.Current.CancellationToken);

            Assert.Equal([path], await NamingAsync(name));
        }
    }

    [Fact]
    public async Task NamingAsync_AfterAnotherFileWithTheSameTimeTookThePath_AnswersFromTheNewText()
    {
        await SettledAsync();

        var written = File.GetLastWriteTimeUtc(paths[5]);
        var saved = Path.Combine(directory.FullName, "saved.new");

        await File.WriteAllTextAsync(saved, OperatingSystem.IsLinux() ? "class Swap5 { int longer; }" : "class Swap5 { }", TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(saved, written);
        File.Move(saved, paths[5], overwrite: true);

        Assert.Equal([paths[5]], await NamingAsync("Swap5"));
        Assert.Empty(await NamingAsync("Name5"));
    }

    [Fact]
    public async Task NamingAsync_AfterTheFolderAboveWasSwapped_AnswersFromTheOtherFolder()
    {
        await SettledAsync();

        var folder = Path.GetDirectoryName(paths[0]) ?? string.Empty;

        Directory.Move(folder, folder + "-old");
        Directory.CreateDirectory(folder);

        foreach (var path in paths)
            await File.WriteAllTextAsync(path, "class Twin { }", TestContext.Current.CancellationToken);

        Assert.Equal(paths, await NamingAsync("Twin"));
        Assert.Empty(await NamingAsync("Name5"));
    }

    private bool IsJournaled => JournalSupport.IsAvailable && VolumeJournal.Of(directory.FullName) is not null;

    private async Task SettledAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        Assert.Equal([paths[0]], await NamingAsync("Name0"));

        while (IsJournaled && words.Held < Files)
        {
            await Task.Delay(100, limit.Token);

            Assert.Equal([paths[0]], await NamingAsync("Name0"));
        }
    }

    private Task<string[]> NamingAsync(string name) => words.NamingAsync(paths, table => table.Named(name), TestContext.Current.CancellationToken);

    private string Written(int index)
    {
        var folder = Directory.CreateDirectory(Path.Combine(directory.FullName, "src")).FullName;
        var path = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"File{index:000}.cs"));

        File.WriteAllText(path, string.Create(CultureInfo.InvariantCulture, $"class Name{index} {{ }}"));

        return path;
    }
}

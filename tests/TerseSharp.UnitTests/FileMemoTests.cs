using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class FileMemoTests : IDisposable
{
    private static readonly DateTime Settled = DateTime.UnixEpoch.AddYears(40);

    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("terse-file-memo-");
    private readonly FileMemo<string> memo = new();

    private string First => Path.Combine(folder.FullName, "first.json");

    private string Second => Path.Combine(folder.FullName, "second.json");

    [Fact]
    public async Task ReadAsync_WhateverHappensToTheFiles_AnswersTheirContent()
    {
        Assert.Equal("-|-", await ReadAsync());

        Write(First, "one");
        Assert.Equal("one|-", await ReadAsync());
        Assert.Equal("one|-", await ReadAsync());

        Write(First, "two");
        Assert.Equal("two|-", await ReadAsync());

        Write(Second, "three");
        Assert.Equal("two|three", await ReadAsync());

        File.Delete(First);
        Assert.Equal("-|three", await ReadAsync());
    }

    [Fact]
    public async Task ReadAsync_UnderAnotherSituation_ReadsAgain()
    {
        await memo.ReadAsync([First], "on", static () => Task.FromResult("on"));

        Assert.Equal("off", await memo.ReadAsync([First], "off", static () => Task.FromResult("off")));
    }

    [Fact]
    public async Task PointerFile_WhoseTextChangedAtTheSameLengthAndTime_IsReadAgain()
    {
        Write(First, "gitdir: a");
        Assert.Equal("gitdir: a", await PointerFiles.ReadAsync(First, TestContext.Current.CancellationToken));

        Write(First, "gitdir: b");
        Assert.Equal("gitdir: b", await PointerFiles.ReadAsync(First, TestContext.Current.CancellationToken));
    }

    public void Dispose() => folder.Delete(recursive: true);

    private static void Write(string path, string text)
    {
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, Settled);
    }

    private Task<string> ReadAsync() => memo.ReadAsync([First, Second], string.Empty, () => Task.FromResult(Text(First) + "|" + Text(Second)));

    private static string Text(string path) => File.Exists(path) ? File.ReadAllText(path) : "-";
}

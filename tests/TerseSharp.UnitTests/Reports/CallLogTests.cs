using TerseSharp.Server.Reports;

namespace TerseSharp.UnitTests.Reports;

public sealed class CallLogTests : IDisposable
{
    private readonly string home = Path.Combine(Path.GetTempPath(), "terse-report-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(home))
            Directory.Delete(home, recursive: true);
    }

    [Theory]
    [InlineData("4 usages in 2 files", "ok")]
    [InlineData("", "ok")]
    [InlineData("ERROR SymbolNotFound: no symbol 'Pay'", "SymbolNotFound")]
    [InlineData("\nERROR Internal: x", "Internal")]
    [InlineData("ERROR MadeUp: x", "Other")]
    [InlineData("ERROR 99: x", "Other")]
    [InlineData("ERROR without a code", "Other")]
    [InlineData("the log says ERROR Timeout: x", "ok")]
    public void Parse_NamesOnlyACodeThisBuildDeclares(string answer, string expected) =>
        Assert.Equal(expected, CallOutcome.Parse(answer));

    [Fact]
    public async Task ReadAsync_ReturnsWhatWasAppendedInsideTheWindowAndSkipsABrokenLine()
    {
        var now = DateTimeOffset.UtcNow;
        var recent = new LoggedCall(now, "1.2.3", "build", "Timeout", 61_000);

        await CallLog.AppendAsync(home, recent);
        await CallLog.AppendAsync(home, recent with { At = now.AddDays(-8) });
        await File.WriteAllTextAsync(Path.Combine(CallLog.Folder(home), "torn.jsonl"), "{\"At\":\nnull\n{}\n", TestContext.Current.CancellationToken);

        Assert.Equal([recent], await CallLog.ReadAsync(home, now.AddDays(-7), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AppendAsync_FromManyCallsAtOnce_LosesNone()
    {
        var call = new LoggedCall(DateTimeOffset.UtcNow, "1.2.3", "build", "ok", 1);

        await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => CallLog.AppendAsync(home, call)));

        Assert.Equal(50, (await CallLog.ReadAsync(home, call.At.AddMinutes(-1), TestContext.Current.CancellationToken)).Count);
    }

    [Fact]
    public async Task Prune_DeletesOnlyFilesOlderThanThirtyDays()
    {
        var folder = Directory.CreateDirectory(CallLog.Folder(home));
        var now = DateTime.UtcNow;

        foreach (var (name, days) in new[] { ("old", 31), ("new", 29) })
        {
            var path = Path.Combine(folder.FullName, name + ".jsonl");

            await File.WriteAllTextAsync(path, string.Empty, TestContext.Current.CancellationToken);
            File.SetLastWriteTimeUtc(path, now.AddDays(-days));
        }

        CallLog.Prune(folder, now);

        Assert.Equal(["new.jsonl"], folder.EnumerateFiles().Select(file => file.Name));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("1", true)]
    [InlineData("0", false)]
    public void Enabled_IsOffOnlyForZero(string? value, bool expected) => Assert.Equal(expected, CallLog.Enabled(value));
}

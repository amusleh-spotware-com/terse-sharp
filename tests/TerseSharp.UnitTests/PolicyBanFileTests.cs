using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PolicyBanFileTests
{
    [Fact]
    public async Task ForAsync_AfterTheSymbolFileChanges_ReadsItAgain()
    {
        var directory = Directory.CreateTempSubdirectory("terse-ban-file-");

        try
        {
            var symbols = Path.Combine(directory.FullName, "BannedSymbols.txt");

            await File.WriteAllTextAsync(Path.Combine(directory.FullName, TerseConfigFile.FileName), """{"policy":{"bans":{"file":"BannedSymbols.txt"}}}""", TestContext.Current.CancellationToken);

            Assert.Empty(await ListedAsync(directory.FullName));

            await WriteAsync(symbols, "T:System.Random", new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc));

            Assert.Equal(["T:System.Random"], await ListedAsync(directory.FullName));

            await WriteAsync(symbols, "T:System.GC", new DateTime(2030, 1, 2, 0, 0, 0, DateTimeKind.Utc));

            Assert.Equal(["T:System.GC"], await ListedAsync(directory.FullName));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task AnalyzeAsync_WithABannedIdThatResolvesToNothing_NamesIt()
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await File.WriteAllTextAsync(Path.Combine(workspace.Files.Root, TerseConfigFile.FileName), """{"policy":{"bans":{"apis":{"T:Gone.SeenByAnalyze":true}}}}""", TestContext.Current.CancellationToken);

        var report = await AnalysisService.AnalyzeAsync(
            workspace.Workspace,
            workspace.Files.OrderServicePath,
            DiagnosticSeverity.Info,
            [],
            includeDeadCode: false,
            maxResults: 200,
            sinceLast: false,
            changed: false,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("policy  bans.apis: T:Gone.SeenByAnalyze resolves to nothing in Fixture.Trading", report, StringComparison.Ordinal);
    }

    private static async Task WriteAsync(string path, string text, DateTime written)
    {
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(path, written);
    }

    private static async Task<string[]> ListedAsync(string root) =>
        [.. (await PolicyCache.ForAsync(root, TestContext.Current.CancellationToken)).Bans.Apis.Select(static entry => entry.Id)];
}

using System.Text;

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class AnswerBoundsE2ETests(TerseServerFixture server)
{
    private const int ProbeLines = 2000;

    [Fact]
    public async Task DiffText_PastTheInlineCeiling_StopsAtALineAndSkipLinesReadsEveryLineOnce()
    {
        var path = Path.Combine(TerseServerFixture.FixtureRoot, "notes.md");
        var original = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        var stamp = File.GetLastWriteTimeUtc(path);

        try
        {
            await File.AppendAllTextAsync(path, Probe(), TestContext.Current.CancellationToken);

            var pages = await PagesAsync();

            Assert.True(pages.Count >= 3, string.Create(CultureInfo.InvariantCulture, $"{pages.Count} pages"));
            Assert.All(pages, page => Assert.InRange(page.Length, 1, 50_000));
            Assert.InRange(pages[0].Length, 40_000, 50_000);
            Assert.Contains("INCOMPLETE - ", pages[0], StringComparison.Ordinal);

            var seen = pages.SelectMany(page => page.Split('\n')).Where(line => line.StartsWith("+probe ", StringComparison.Ordinal)).ToArray();

            Assert.Equal(ProbeLines, seen.Length);
            Assert.Equal(ProbeLines, seen.Distinct(StringComparer.Ordinal).Count());
        }
        finally
        {
            await File.WriteAllBytesAsync(path, original, TestContext.Current.CancellationToken);
            File.SetLastWriteTimeUtc(path, stamp);
        }
    }

    [Fact]
    public async Task GetSymbolSource_WithABatchPastTheInlineCeiling_EndsWithPartialAndNamesTheIdsNotReached()
    {
        var ids = Enumerable.Repeat("ExactSaturation", 20).ToArray();
        var text = await server.CallAsync("get_symbol_source", new() { ["symbolIds"] = ids, ["verbose"] = true });
        var next = Assert.Single(text.Split('\n'), line => line.StartsWith("next: get_symbol_source symbolIds=[", StringComparison.Ordinal));
        var left = next.Split("\"ExactSaturation\"").Length - 1;

        Assert.InRange(text.Length, 30_000, 50_000);
        Assert.InRange(left, 1, 19);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"\nPARTIAL {20 - left} of 20 symbolIds answered before the 47104-character ceiling"), text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_ForTwoTypesOfOneName_HeadsEachWithItsIdAndPrintsNoCountOfOne()
    {
        var text = await server.CallAsync("get_type_outline", new() { ["symbolIds"] = new[] { "Alpha.DuplicatedName", "Beta.DuplicatedName" } });

        Assert.StartsWith("2 types\ntype T:Fixture.Trading.Alpha.DuplicatedName\nDuplicatedName  class public", text, StringComparison.Ordinal);
        Assert.Contains("\ntype T:Fixture.Trading.Beta.DuplicatedName\nDuplicatedName  class public", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\n1 types", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_AndGetSymbolSourceOfAType_PrintNoSymbolIdsLine()
    {
        var outline = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "OrderService" });
        var source = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "OrderService" });

        Assert.Contains("OrderService.SubmitTwice", outline, StringComparison.Ordinal);
        Assert.Contains("OrderService.SubmitTwice", source, StringComparison.Ordinal);
        Assert.DoesNotContain("symbolIds=[", outline, StringComparison.Ordinal);
        Assert.DoesNotContain("symbolIds=[", source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangedFiles_OverTwoFiles_StillEndsWithAPathsArgument()
    {
        string[] names = ["notes.md", "headings.md"];
        var paths = Array.ConvertAll(names, name => Path.Combine(TerseServerFixture.FixtureRoot, name));
        var originals = await Task.WhenAll(paths.Select(path => File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)));
        var stamps = Array.ConvertAll(paths, File.GetLastWriteTimeUtc);

        try
        {
            foreach (var path in paths)
                await File.AppendAllTextAsync(path, "\nlift probe\n", TestContext.Current.CancellationToken);

            var text = await server.CallAsync("changed_files", new() { ["paths"] = names });
            var batch = Assert.Single(text.Split('\n'), line => line.StartsWith("paths=[", StringComparison.Ordinal));

            Assert.Contains("notes.md\"", batch, StringComparison.Ordinal);
            Assert.Contains("headings.md\"", batch, StringComparison.Ordinal);
        }
        finally
        {
            for (var index = 0; index < paths.Length; index++)
            {
                await File.WriteAllBytesAsync(paths[index], originals[index], TestContext.Current.CancellationToken);
                File.SetLastWriteTimeUtc(paths[index], stamps[index]);
            }
        }
    }

    [Fact]
    public async Task FindFiles_WithRootAndAGlobOpeningWithAFolder_ListsThatFolderEvenThroughALink()
    {
        var root = Directory.CreateTempSubdirectory("terse-reach-");
        var target = Directory.CreateTempSubdirectory("terse-reach-target-");

        try
        {
            Directory.CreateDirectory(Path.Combine(root.FullName, "plain", "deep"));
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "plain", "near.sln"), "x", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "plain", "deep", "far.sln"), "x", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(target.FullName, "behind.sln"), "x", TestContext.Current.CancellationToken);
            Assert.SkipUnless(Linked(Path.Combine(root.FullName, "linked"), target.FullName), "this account may not create folder links");

            var plain = await FoundAsync(root.FullName, "plain/*.{sln,slnx}");
            var linked = await FoundAsync(root.FullName, "linked/*.{sln,slnx}");
            var whole = await FoundAsync(root.FullName, "*.{sln,slnx}");
            var batch = await server.CallAsync("find_files", new() { ["root"] = root.FullName, ["globs"] = new[] { "*.{sln,slnx}", "linked/*.{sln,slnx}" } });

            Assert.StartsWith("1 files\n", plain, StringComparison.Ordinal);
            Assert.Contains("near.sln", plain, StringComparison.Ordinal);
            Assert.StartsWith("1 files\n", linked, StringComparison.Ordinal);
            Assert.Contains(Path.Combine("linked", "behind.sln"), linked, StringComparison.Ordinal);
            Assert.StartsWith("2 files\n", whole, StringComparison.Ordinal);
            Assert.DoesNotContain("behind.sln", whole, StringComparison.Ordinal);
            Assert.Contains(Path.Combine("linked", "behind.sln"), batch, StringComparison.Ordinal);
        }
        finally
        {
            root.Delete(recursive: true);
            target.Delete(recursive: true);
        }
    }

    private Task<string> FoundAsync(string root, string glob) =>
        server.CallAsync("find_files", new() { ["root"] = root, ["glob"] = glob });

    private static bool Linked(string link, string target)
    {
        try
        {
            return Directory.CreateSymbolicLink(link, target).Exists;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private async Task<List<string>> PagesAsync()
    {
        List<string> pages = [];
        var skip = 0;

        do
        {
            var page = await server.CallAsync("diff_text", new() { ["path"] = "notes.md", ["skipLines"] = skip });

            pages.Add(page);
            skip = Continuation(page);
        }
        while (skip > 0 && pages.Count < 10);

        return pages;
    }

    private static int Continuation(string text)
    {
        const string Marker = "next: skipLines=";

        var at = text.IndexOf(Marker, StringComparison.Ordinal);

        if (at < 0)
            return 0;

        var rest = text.AsSpan(at + Marker.Length);

        return int.Parse(rest[..rest.IndexOf(' ')], CultureInfo.InvariantCulture);
    }

    private static string Probe()
    {
        var text = new StringBuilder("\n");

        for (var line = 0; line < ProbeLines; line++)
            text.Append(CultureInfo.InvariantCulture, $"probe {line} ").Append('x', 50).Append('\n');

        return text.ToString();
    }
}

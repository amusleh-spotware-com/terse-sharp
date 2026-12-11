using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class CallArgumentsTests
{
    private const string Unused = "{\"path\": \"unused.cs\"}";

    [Fact]
    public async Task ResolveAsync_ForALiteralObject_AnswersItUnchangedWithoutReadingStandardInput()
    {
        using var input = new StringReader(Unused);

        var resolved = await CallArguments.ResolveAsync("{\"path\": \"src/App.cs\"}", input, TestContext.Current.CancellationToken);

        Assert.True(resolved.IsOk);
        Assert.Equal("{\"path\": \"src/App.cs\"}", resolved.Value);
        Assert.Equal(Unused, await input.ReadToEndAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ResolveAsync_ForNoArguments_AnswersNullWithoutReadingStandardInput()
    {
        using var input = new StringReader(Unused);

        var resolved = await CallArguments.ResolveAsync(null, input, TestContext.Current.CancellationToken);

        Assert.True(resolved.IsOk);
        Assert.Null(resolved.Value);
        Assert.Equal(Unused, await input.ReadToEndAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ResolveAsync_ForADash_ReadsTheObjectFromStandardInput()
    {
        using var input = new StringReader("{\"paths\": [\"a.cs\", \"b.cs\"]}\n");

        var resolved = await CallArguments.ResolveAsync("-", input, TestContext.Current.CancellationToken);

        Assert.True(resolved.IsOk);
        Assert.Equal("{\"paths\": [\"a.cs\", \"b.cs\"]}\n", resolved.Value);
    }

    [Fact]
    public async Task ResolveAsync_ForAnAtPath_ReadsTheObjectFromThatFile_PastTheWindowsCommandLineLimit()
    {
        var root = Directory.CreateTempSubdirectory("terse-call-").FullName;

        try
        {
            var file = Path.Combine(root, "edits.json");
            var json = "{\"edits\": [" + string.Join(", ", Enumerable.Repeat("{\"oldText\": \"a\", \"newText\": \"b\"}", 2000)) + "]}";
            await File.WriteAllTextAsync(file, json, TestContext.Current.CancellationToken);
            using var input = new StringReader("{}");

            var resolved = await CallArguments.ResolveAsync("@" + file, input, TestContext.Current.CancellationToken);

            Assert.True(json.Length > 32_767);
            Assert.True(resolved.IsOk);
            Assert.Equal(json, resolved.Value);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ResolveAsync_ForAnAtPathThatDoesNotExist_AnswersInvalidArgumentNamingTheFile()
    {
        var missingFile = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var missingDirectory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName(), "edits.json");
        using var input = new StringReader("{}");

        foreach (var missing in new[] { missingFile, missingDirectory })
        {
            var resolved = await CallArguments.ResolveAsync("@" + missing, input, TestContext.Current.CancellationToken);
            var rendered = resolved.Error!.Render();

            Assert.False(resolved.IsOk);
            Assert.Contains("ERROR InvalidArgument", rendered, StringComparison.Ordinal);
            Assert.Contains("--json @" + missing + ": file not found", rendered, StringComparison.Ordinal);
            Assert.Contains("--json -", rendered, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ResolveAsync_ForABareAt_AnswersThatItNamesNoFile()
    {
        using var input = new StringReader("{}");

        var resolved = await CallArguments.ResolveAsync("@", input, TestContext.Current.CancellationToken);

        Assert.False(resolved.IsOk);
        Assert.Contains("--json @ names no file", resolved.Error!.Render(), StringComparison.Ordinal);
    }
}

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class NewFileEndingE2ETests(TerseServerFixture server)
{
    private const string Unix = "#!/bin/bash\nset -e\necho done\n";
    private const string Windows = "one\r\ntwo\r\n";
    private const string Script = "new-ending-probe.sh";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WriteText_ANewFileOutsideTheWorkspace_KeepsTheLineEndingsItWasSent(bool batch)
    {
        var sandbox = Directory.CreateTempSubdirectory("terse-outside-ending-");

        try
        {
            var script = Path.Combine(sandbox.FullName, "run.sh");
            var notes = Path.Combine(sandbox.FullName, "notes.txt");
            var answer = batch
                ? await server.CallAsync("write_text", new() { ["files"] = new[] { Entry(script, Unix), Entry(notes, Windows) }, ["force"] = true })
                : await SingleAsync(script, Unix) + await SingleAsync(notes, Windows);

            Assert.DoesNotContain("ERROR", answer, StringComparison.Ordinal);
            Assert.DoesNotContain("lineEndings=", answer, StringComparison.Ordinal);
            Assert.Equal(Unix, await File.ReadAllTextAsync(script, TestContext.Current.CancellationToken));
            Assert.Equal(Windows, await File.ReadAllTextAsync(notes, TestContext.Current.CancellationToken));
        }
        finally
        {
            sandbox.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("write_text", "files", "content")]
    [InlineData("edit_text", "edits", "newText")]
    public async Task ANewShellScriptInTheWorkspace_TakesTheEndOfLineEditorConfigDeclares(string tool, string batch, string text)
    {
        var full = Path.Combine(TerseServerFixture.FixtureRoot, Script);

        try
        {
            var answer = await server.CallAsync(tool, new() { [batch] = new[] { new Dictionary<string, object?> { ["path"] = Script, [text] = Unix } } });

            Assert.DoesNotContain("ERROR", answer, StringComparison.Ordinal);
            Assert.Equal(Unix, await File.ReadAllTextAsync(full, TestContext.Current.CancellationToken));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Script, ["delete"] = true });
        }
    }

    private Task<string> SingleAsync(string path, string content) =>
        server.CallAsync("write_text", new() { ["path"] = path, ["content"] = content, ["force"] = true });

    private static Dictionary<string, object?> Entry(string path, string content) => new() { ["path"] = path, ["content"] = content };
}

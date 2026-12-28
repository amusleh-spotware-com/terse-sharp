using TerseSharp.Server.Reports;

namespace TerseSharp.UnitTests.Reports;

public sealed class GitHubIssuesTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "terse-report-tests", Guid.NewGuid().ToString("N"));

    public GitHubIssuesTests() => Directory.CreateDirectory(root);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public async Task OpenAsync_PassesTheRepositoryTheTitleAndTheWholeBodyToTheCommandLineTool()
    {
        var issues = new GitHubIssues(await StubAsync("https://github.com/x/y/issues/7"));

        var opened = await issues.OpenAsync("find_usages misses a caller", "first line\nsecond `line`\n", TestContext.Current.CancellationToken);
        var arguments = await ReadAsync("arguments.txt");

        Assert.Equal("https://github.com/x/y/issues/7", opened.Value);
        Assert.Contains("issue create -R amusleh-spotware-com/terse-sharp --title", arguments, StringComparison.Ordinal);
        Assert.Contains("find_usages misses a caller", arguments, StringComparison.Ordinal);
        Assert.Contains("--body-file", arguments, StringComparison.Ordinal);
        Assert.Equal("first line\nsecond `line`\n", await ReadAsync("body.txt"));
        Assert.False(File.Exists(arguments.Trim().Split(' ')[^1].Trim('"')), "the temporary body file was left behind");
    }

    [Fact]
    public async Task SearchAsync_ReadsTheNumberTitleAndStateOfEachIssue()
    {
        var issues = new GitHubIssues(await StubAsync("""[{"number":32,"state":"CLOSED","title":"slow"}]"""));

        var found = await issues.SearchAsync("find_usages in:title,body", TestContext.Current.CancellationToken);

        Assert.Equal([new KnownIssue(32, "slow", "CLOSED")], found.Value!);
    }

    [Fact]
    public async Task SearchAsync_ForAnAnswerThatIsNotJson_FailsInsteadOfAnsweringNoIssue()
    {
        var issues = new GitHubIssues(await StubAsync("not json"));

        Assert.False((await issues.SearchAsync("x", TestContext.Current.CancellationToken)).IsOk);
    }

    [Fact]
    public async Task ReadyAsync_WhenTheToolIsMissing_SaysHowToGetIt()
    {
        var ready = await new GitHubIssues(Path.Combine(root, "absent-gh")).ReadyAsync(TestContext.Current.CancellationToken);

        Assert.Contains("https://cli.github.com", ready.Error!.Remedy, StringComparison.Ordinal);
    }

    private Task<string> ReadAsync(string name) => File.ReadAllTextAsync(Path.Combine(root, name), TestContext.Current.CancellationToken);

    private async Task<string> StubAsync(string answer)
    {
        await File.WriteAllTextAsync(Path.Combine(root, "answer.txt"), answer, TestContext.Current.CancellationToken);

        var path = Path.Combine(root, OperatingSystem.IsWindows() ? "gh.cmd" : "gh");
        var script = OperatingSystem.IsWindows()
            ? "@echo off\r\necho %*> \"%~dp0arguments.txt\"\r\n:next\r\nif \"%~1\"==\"\" goto done\r\nif \"%~1\"==\"--body-file\" copy /y \"%~2\" \"%~dp0body.txt\" >nul\r\nshift /1\r\ngoto next\r\n:done\r\ntype \"%~dp0answer.txt\"\r\n"
            : "#!/bin/sh\nhere=$(dirname \"$0\")\necho \"$*\" > \"$here/arguments.txt\"\nwhile [ $# -gt 0 ]; do\n  if [ \"$1\" = --body-file ]; then cp \"$2\" \"$here/body.txt\"; fi\n  shift\ndone\ncat \"$here/answer.txt\"\n";

        await File.WriteAllTextAsync(path, script, TestContext.Current.CancellationToken);

        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        return path;
    }
}

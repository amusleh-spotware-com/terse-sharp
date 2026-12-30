using System.Text.Json.Nodes;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class GuardBatchTests : IDisposable
{
    private readonly DirectoryInfo scratch = Directory.CreateTempSubdirectory("terse-guard-batch-");

    public GuardBatchTests()
    {
        File.WriteAllText(Path.Combine(scratch.FullName, "Probe.csproj"), "<Project />");
        scratch.CreateSubdirectory("src");
    }

    private string Out => scratch.FullName.Replace('\\', '/');

    public void Dispose() => scratch.Delete(recursive: true);

    [Theory]
    [InlineData("git add a && git commit -m x && git log --oneline -1")]
    [InlineData("npm ci && git status --short && npm test")]
    [InlineData("git status --short; npm test")]
    [InlineData("git fetch && git diff --stat && git pull")]
    [InlineData("git diff --quiet || git commit -am x")]
    [InlineData("git commit -m x && git show --stat HEAD | tail -5")]
    [InlineData("git push; git tag --list; git ls-remote --tags; git describe")]
    [InlineData("npm test; ls src | head -5")]
    [InlineData("npm run a && find . -name \"*.cs\" | wc -l")]
    [InlineData("npm run a && wc -l src/A.cs")]
    [InlineData("grep -q TODO README.md && rm README.md")]
    [InlineData("npm run a $(date) && sed -n 1,5p README.md")]
    [InlineData("for f in a b; do git status --short; npm run $f; done")]
    [InlineData("git ls-files | xargs npx eslint")]
    [InlineData("npm ci; bash -c 'git status --short'")]
    public void Guard_ForACheapReadBesideWorkNothingReplaces_RunsItAsWritten(string command)
    {
        var verdict = Bash(command);

        Assert.False(verdict.Denied, verdict.Reason);
        Assert.Null(verdict.Rewrite);
        Assert.Equal("{}", ToolGuard.Render(verdict));
    }

    [Theory]
    [InlineData("npm ci && cat src/A.cs && npm test", "get_file_outline path=\"src/A.cs\"")]
    [InlineData("git diff || npm test", "diff_symbols")]
    [InlineData("(npm test; cat src/A.cs)", "get_file_outline path=\"src/A.cs\"")]
    [InlineData("git add a && git diff --cached | tee out.txt", "diff_symbols staged=true")]
    [InlineData("npm test; cat src/A.cs | python x.py", "get_file_outline path=\"src/A.cs\"")]
    public void Guard_ForASourceReadThatCannotBeTakenOutOfABatch_RunsItAndNamesTheCall(string command, string call)
    {
        var verdict = Bash(command);
        var hook = JsonNode.Parse(ToolGuard.Render(verdict))!["hookSpecificOutput"]!.AsObject();

        Assert.False(verdict.Denied, verdict.Reason);
        Assert.Null(verdict.Rewrite);
        Assert.EndsWith("next time call: " + call, hook["additionalContext"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.False(hook.ContainsKey("permissionDecision"));
        Assert.False(hook.ContainsKey("updatedInput"));
        Assert.Contains("\"standDown\":false", ToolGuard.Entry("{}", verdict), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("npm install; Get-Content README.md")]
    [InlineData("npm install; Get-Content src/App/OrderService.cs")]
    [InlineData("npm install; Get-ChildItem src")]
    public void PowerShell_ForAReadBesideWork_RunsTheBatchAsWritten(string command)
    {
        var verdict = Inspect("PowerShell", "command", command);

        Assert.False(verdict.Denied, verdict.Reason);
        Assert.Null(verdict.Rewrite);
    }

    [Theory]
    [InlineData("cat src/A.cs; cat src/B.cs")]
    [InlineData("git status && git diff")]
    [InlineData("cd src && git status --short")]
    [InlineData("echo log; git log -3")]
    [InlineData("export A=1; X=$(date); git status")]
    [InlineData("git diff | python x.py")]
    [InlineData("for f in src/A.cs src/B.cs; do cat $f; done")]
    [InlineData("npm ci && git status && dotnet build")]
    [InlineData("npm test && sed -i s/a/b/ src/A.cs")]
    [InlineData("npm test && cat README.md > src/A.cs")]
    [InlineData("npm test && find . -name \"*.cs\" -delete")]
    public void Guard_ForReadsAloneOrABuildOrAWriteToSource_StillRefusesTheWhole(string command)
    {
        var verdict = Bash(command);

        Assert.True(verdict.Denied, command);
        Assert.Null(verdict.Rewrite);
    }

    [Theory]
    [InlineData("npm test; git status --short; cat src/A.cs", "npm test; git status --short")]
    [InlineData("npm test; git log --oneline -3; dotnet build", "npm test; git log --oneline -3")]
    public void Guard_ForABatchItCanRewrite_KeepsTheCheapReadAndTakesOutTheRest(string command, string rewrite) =>
        Assert.Equal(rewrite, Bash(command).Rewrite);

    [Theory]
    [InlineData("cat > benchmarks/bench.py <<'EOF'\nprint(1)\nEOF")]
    [InlineData("mkdir -p b && cat > b/bench.py <<'EOF' && dotnet publish -c Release\nimport os\ndotnet build\nEOF")]
    [InlineData("S=src; cat > \"$S/ws.sh\" <<'EOF'\necho hi\nEOF")]
    [InlineData("cat README.md > copy.md")]
    [InlineData("grep foo src > hits.txt")]
    [InlineData("cat src/App/OrderService.cs > out.txt")]
    [InlineData("echo x | tee notes.json")]
    public void Guard_ForAShellWriteToAFileThatIsNoSource_RunsItAsWritten(string command)
    {
        var verdict = Bash(command);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("cat > b/bench.sh <<'EOF' && bash b/bench.sh\ndotnet build\nEOF")]
    [InlineData("cat > b/Bench.cs <<'EOF' && npm test\nclass A;\nEOF")]
    [InlineData("cat README.md > Views/Main.xaml")]
    public void Guard_ForAStoredScriptThatRunsOrAWriteToSource_StillDeniesIt(string command) =>
        Assert.True(Bash(command).Denied, command);

    [Theory]
    [InlineData("dotnet build OUT")]
    [InlineData("dotnet build OUT/Probe.csproj")]
    [InlineData("cd OUT && dotnet test")]
    [InlineData("cat OUT/A.cs")]
    [InlineData("ls OUT/*.cs")]
    [InlineData("grep -rn Foo OUT --include=*.cs")]
    [InlineData("find OUT -name \"*.cs\"")]
    [InlineData("sed -i s/a/b/ OUT/A.cs")]
    [InlineData("cat > OUT/B.cs <<'EOF'\nclass A;\nEOF")]
    [InlineData("git -C OUT status")]
    public void Guard_ForAScratchProjectInTheTempFolder_LeavesItAlone(string template)
    {
        var verdict = Bash(template.Replace("OUT", Out, StringComparison.Ordinal));

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("Read", "file_path", "A.cs")]
    [InlineData("Edit", "file_path", "A.cs")]
    [InlineData("Write", "file_path", "Probe.csproj")]
    [InlineData("Glob", "pattern", "src/**/*.cs")]
    public void Guard_ForABuiltInOnAScratchProject_LeavesItAlone(string tool, string key, string file)
    {
        var path = Path.Combine(scratch.FullName, file);

        Assert.False(Inspect(tool, key, path).Denied);
        Assert.True(Inspect(tool, key, path, scratch.FullName).Denied);
    }

    [Fact]
    public void Guard_ForAGrepOverAScratchProject_LeavesItAlone()
    {
        var input = new JsonObject { ["pattern"] = "Foo", ["glob"] = "*.cs", ["path"] = scratch.FullName };

        Assert.False(ToolGuard.Inspect("Grep", input, Fixtures.RepositoryRoot).Denied);
        Assert.True(ToolGuard.Inspect("Grep", input, scratch.FullName).Denied);
    }

    [Theory]
    [InlineData("dotnet build")]
    [InlineData("git status")]
    [InlineData("cat A.cs")]
    [InlineData("cat OUT/A.cs")]
    [InlineData("cd OUT && dotnet test")]
    public void Guard_ForASessionThatWorksInATempTree_StillGuardsThatTree(string template)
    {
        var command = template.Replace("OUT", Out, StringComparison.Ordinal);

        Assert.True(Inspect("Bash", "command", command, scratch.FullName).Denied, command);
        Assert.True(Inspect("Bash", "command", command, Path.Combine(scratch.FullName, "src")).Denied, command);
    }

    [Theory]
    [InlineData("cat OUT/A.cs src/B.cs")]
    [InlineData("cat src/B.cs > OUT/A.cs")]
    [InlineData("cd OUT && dotnet build SERVED/TerseSharp.slnx")]
    public void Guard_ForAScratchFolderBesideTheServedTree_StillDeniesIt(string template)
    {
        var command = template
            .Replace("OUT", Out, StringComparison.Ordinal)
            .Replace("SERVED", Fixtures.RepositoryRoot.Replace('\\', '/'), StringComparison.Ordinal);

        Assert.True(Bash(command).Denied, command);
    }

    private static GuardVerdict Bash(string command) => Inspect("Bash", "command", command);

    private static GuardVerdict Inspect(string tool, string key, string value, string? cwd = null) =>
        ToolGuard.Inspect(tool, new JsonObject { [key] = value }, cwd ?? Fixtures.RepositoryRoot);
}

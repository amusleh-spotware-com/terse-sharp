using System.Text.Json.Nodes;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class GuardBatchTests : IDisposable
{
    private static readonly (bool Denied, string? Rewrite) RefusedWhole = (true, null);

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
    [InlineData("npm ci && git log $(git describe --tags --abbrev=0)..HEAD")]
    [InlineData("npm ci && sed -n '5,+3p;10q' README.md")]
    [InlineData("npm ci && awk '$1 > 5 {print $2}' README.md")]
    [InlineData("npm ci && awk '{print $1 \"|\" $2}' README.md")]
    [InlineData("npm ci && awk '{print $1 \" > \\\"|\" $2}' README.md")]
    [InlineData("npm ci && sed -n '/^## /{p;q}' README.md")]
    [InlineData("npm ci && cat README.md | sort -o out.txt")]
    [InlineData("npm ci 2>&1 && cat README.md")]
    [InlineData("npm ci && cat README.md | xargs -n1 npx eslint")]
    [InlineData("timeout 60 npm test && git status --short")]
    [InlineData("git status --short && git commit -m \"fix dotnet build\"")]
    [InlineData("git status --short && docker run img dotnet test && npm test")]
    [InlineData("npm ci \\\n  --silent && git status")]
    [InlineData("npm run lint > lint.log 2>&1; tail -20 lint.log")]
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
    public void Guard_ForReadsAloneOrABuildOrAWriteToSource_StillRefusesTheWhole(string command) =>
        Assert.Equal(RefusedWhole, Refusal(command));

    [Theory]
    [InlineData("npm test; git status --short; cat src/A.cs", "npm test; git status --short")]
    [InlineData("npm test; git log --oneline -3; dotnet build", "npm test; git log --oneline -3")]
    [InlineData("dotnet build -o out; npm run a > out.txt; git log -3", "npm run a > out.txt; git log -3")]
    [InlineData("dotnet build; .venv/bin/python x.py; ls docs", ".venv/bin/python x.py; ls docs")]
    [InlineData("! dotnet test; git push; cat src/A.cs", "git push")]
    [InlineData("dotnet build; git commit -m 'clean bin and obj'; git push", "git commit -m 'clean bin and obj'; git push")]
    [InlineData("grep -c Failed test.log; git add a; dotnet test > test.log", "grep -c Failed test.log; git add a")]
    [InlineData("npm ci && git log \"$(cat $(dotnet build))\"", "npm ci")]
    public void Guard_ForABatchItCanRewrite_KeepsTheCheapReadAndTakesOutTheRest(string command, string rewrite) =>
        Assert.Equal(rewrite, Bash(command).Rewrite);

    [Theory]
    [InlineData("dotnet test > test.log 2>&1; npm run lint; grep -c Failed test.log", "npm run lint")]
    [InlineData("dotnet build > build.log 2>&1; tail -20 build.log; git add -A", "git add -A")]
    [InlineData("dotnet test > test.log 2>&1; gh run list; cat test.log | tail -20", "gh run list")]
    [InlineData("dotnet test &> test.log; npm run lint; wc -l *.log", "npm run lint")]
    [InlineData("dotnet test >| test.log; npm run lint; tail -3 test.log", "npm run lint")]
    [InlineData("dotnet test >> \"my logs/test.log\"; npm run lint; tail -3 \"my logs/test.log\"", "npm run lint")]
    [InlineData("dotnet test --logger trx; npm run a; cat TestResults/*.trx", "npm run a")]
    [InlineData("dotnet test --logger 'trx;LogFileName=r.trx' --results-directory out; npm run a; cat out/r.trx", "npm run a")]
    [InlineData("dotnet test --logger \"html;LogFileName=r.html\"; npm run a; cat r.html", "npm run a")]
    [InlineData("dotnet test --results-directory ./out/; npm run a; ls out", "npm run a")]
    [InlineData("dotnet test --results-directory \"my out\"; npm run a; ls \"my out\"", "npm run a")]
    [InlineData("dotnet test --collect 'XPlat Code Coverage'; npm run a; head -5 cov/coverage.cobertura.xml", "npm run a")]
    [InlineData("dotnet build -bl:msbuild.binlog; npm run a; ls -la msbuild.binlog", "npm run a")]
    [InlineData("dotnet build -bl; npm run a; ls -la *.binlog", "npm run a")]
    [InlineData("dotnet build -o out; npm run a; ls out", "npm run a")]
    [InlineData("dotnet build --output=out; npm run a; ls out/net11.0", "npm run a")]
    [InlineData("dotnet build; npm run a; ls src/App/bin/Debug", "npm run a")]
    [InlineData("dotnet build; npm run a; ls src/App/obj", "npm run a")]
    [InlineData("dotnet build; npm run a; find . -name '*.dll'", "npm run a")]
    [InlineData("dotnet test >& test.log; npm run a; tail -3 test.log", "npm run a")]
    [InlineData("dotnet build; npm run a; cp src/App/bin/Release/App.dll dist", null)]
    [InlineData("dotnet test > test.log; npm run lint; python parse.py test.log", null)]
    [InlineData("dotnet test | tee test.log; npm run lint; grep -c Failed test.log", null)]
    public void Guard_ForAReadOfALogWhoseProducerItTakesOut_NeverRunsThatRead(string command, string? rewrite)
    {
        var verdict = Bash(command);

        Assert.True(verdict.Denied, command);
        Assert.Equal(rewrite, verdict.Rewrite);
    }

    [Theory]
    [InlineData("git ls-files '*.csproj' | xargs -n1 dotnet build")]
    [InlineData("find . -name '*.csproj' | xargs dotnet build")]
    [InlineData("cat list.txt | xargs -n1 dotnet test")]
    [InlineData("ls tests | xargs -I{} dotnet test tests/{}")]
    [InlineData("ls tests | xargs -I{} sh -c 'dotnet test tests/{}'")]
    [InlineData("ls *.csproj | parallel -j2 dotnet build {}")]
    [InlineData("git ls-files '*.cs' | xargs sed -i 's/foo/bar/g'")]
    [InlineData("find src -name '*.cs' -print0 | xargs -0 sed -i s/a/b/")]
    [InlineData("grep -rl foo src | xargs sed -i s/a/b/")]
    [InlineData("rg -l foo src | xargs perl -pi -e s/a/b/")]
    [InlineData("find src -name '*.cs' | xargs cat")]
    [InlineData("find src -name '*.cs' | xargs grep foo")]
    [InlineData("npm ci && cat README.md | tee src/A.cs")]
    [InlineData("npm ci && find . -name '*.csproj' -exec dotnet build {} \\;")]
    public void Guard_ForAReadThatFeedsAReplacedCommandOrASourceWrite_RefusesTheWhole(string command) =>
        Assert.Equal(RefusedWhole, Refusal(command));

    [Theory]
    [InlineData("cat > \"src/My App/A.cs\" <<'EOF'\nclass A;\nEOF")]
    [InlineData("cat > 'My App/App.csproj' <<'EOF'\n<Project />\nEOF")]
    [InlineData("cat README.md > \"src/My File.cs\"")]
    [InlineData("cat README.md >| src/A.cs")]
    [InlineData("npm ci && cat README.md >| src/A.cs")]
    [InlineData("cat README.md >& src/A.cs")]
    [InlineData("cat README.md >&src/A.cs")]
    [InlineData("npm ci && cat README.md >& src/A.cs")]
    [InlineData("npm ci && cat README.md | sort -o src/A.cs")]
    [InlineData("npm ci && cat README.md | sort -k2 -uosrc/A.cs")]
    [InlineData("npm ci && cat README.md | sort --output=src/A.cs")]
    [InlineData("npm ci && cat README.md | sort --output src/A.cs")]
    [InlineData("npm ci && cat README.md | sponge src/A.cs")]
    [InlineData("npm ci && awk '{print \"a|b\" | \"sh\"}' README.md")]
    [InlineData("npm ci && awk '/\"/ {print \"x\" | \"sh\"}' README.md")]
    [InlineData("npm ci && sed -n '/^## /{p;w src/A.cs' -e '}' README.md")]
    [InlineData("npm ci && sed -n '/^## /{p;w src/A.cs}' README.md")]
    [InlineData("cat README.md > out.txt > src/A.cs")]
    [InlineData("cat README.md > src/A.{cs,txt}")]
    [InlineData("cat README.md > src/A.c\"s\"")]
    [InlineData("cat README.md > $FILE")]
    [InlineData("npm ci && cat README.md>src/A.cs")]
    [InlineData("npm ci && cat \"x\">src/A.cs")]
    [InlineData("npm ci && sed -n 'w src/A.cs' README.md")]
    [InlineData("npm ci && sed 's/a/b/w src/A.cs' README.md")]
    [InlineData("npm ci && sed --expression='s/a/b/w src/A.cs' README.md")]
    [InlineData("npm ci && sed -f edit.sed README.md")]
    [InlineData("npm ci && sed -i s/a/b/ \\\n src/A.cs")]
    public void Guard_ForASourceWriteHoweverItsTargetIsSpelled_RefusesTheWhole(string command) =>
        Assert.Equal(RefusedWhole, Refusal(command));

    [Theory]
    [InlineData("tail -5 <(dotnet test 2>&1) > out.txt")]
    [InlineData("grep error <(dotnet build) > errors.txt")]
    [InlineData("cat $(dotnet build) > out.txt")]
    [InlineData("npm ci && cat README.md `dotnet build`")]
    [InlineData("npm ci && git log $(dotnet build)")]
    [InlineData("npm ci && awk '{system(\"dotnet build\")}' README.md")]
    public void Guard_ForABuildInsideASubstitutionOfARead_RefusesTheWhole(string command) =>
        Assert.Equal(RefusedWhole, Refusal(command));

    [Theory]
    [InlineData("dotnet build \\\n  -c Release")]
    [InlineData("npm ci && git status --short && dotnet build \\\n  -c Release")]
    [InlineData("cat README.md; dotnet build \\\n  -c Release")]
    [InlineData("git diff; npm test; dotnet test \\\n --filter X")]
    [InlineData("time dotnet build")]
    [InlineData("npm ci && cat README.md && time dotnet build")]
    [InlineData("npm ci && git status && pwsh -c 'dotnet build'")]
    [InlineData("npm ci && git status && winpty dotnet build")]
    [InlineData("npm ci && git status && eval \"dotnet build\"")]
    [InlineData("npm ci && git status && case x in y) ls;; x) dotnet build;; esac")]
    [InlineData("npm ci && git status && f() { dotnet build; }; f")]
    [InlineData("npm ci && git status && echo $(dotnet build)")]
    [InlineData("npm ci && git status && cp a.md src/A.cs")]
    [InlineData("timeout 60 dotnet test")]
    [InlineData("timeout -k 5 60 dotnet test")]
    [InlineData("nohup dotnet build")]
    [InlineData("nice -n 5 dotnet build")]
    [InlineData("stdbuf -oL dotnet test")]
    [InlineData("watch 'dotnet build -c Release'")]
    public void Guard_ForWorkTheGuardCannotVouchFor_RefusesTheWhole(string command) =>
        Assert.Equal(RefusedWhole, Refusal(command));

    [Theory]
    [InlineData("time npm ci")]
    [InlineData("timeout 60 cat src/A.cs")]
    [InlineData("ls | parallel npx eslint {}")]
    [InlineData("ssh host \\\n  dotnet build")]
    [InlineData("echo \\>| npx foo")]
    public void Guard_ForALauncherAroundWhatNothingReplaces_LeavesItAlone(string command)
    {
        var verdict = Bash(command);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("cat > benchmarks/bench.py <<'EOF'\nprint(1)\nEOF")]
    [InlineData("mkdir -p b && cat > b/bench.py <<'EOF' && dotnet publish -c Release\nimport os\ndotnet build\nEOF")]
    [InlineData("S=src; cat > \"$S/ws.sh\" <<'EOF'\necho hi\nEOF")]
    [InlineData("cat README.md > copy.md")]
    [InlineData("grep foo src > hits.txt")]
    [InlineData("cat src/App/OrderService.cs > out.txt")]
    [InlineData("echo x | tee notes.json")]
    [InlineData("cat > \"my notes/a b.md\" <<'EOF'\nhi\nEOF")]
    [InlineData("cat README.md >| copy.md")]
    [InlineData("cat README.md >& copy.md")]
    [InlineData("cat README.md > \"$OUT/copy.md\"")]
    [InlineData("npm ci && cat README.md>copy.md")]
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

    [Fact]
    public void Into_ForThousandsOfGroupsInOneWord_StopsAtTheLimitAndEndsWithTheFence()
    {
        List<string> operands = [];

        BraceExpansion.Into(string.Concat(Enumerable.Repeat("{a,b}", 100_000)), operands);

        Assert.Equal(BraceExpansion.MaxAlternatives + 1, operands.Count);
        Assert.Equal(".", operands[^1]);
    }

    [Fact]
    public void Guard_ForAWordOfTwentyThousandBraceGroups_AnswersInsteadOfEndingTheHook() =>
        Assert.True(Bash("cat " + string.Concat(Enumerable.Repeat("{a,b}", 20_000))).Denied);

    private static (bool Denied, string? Rewrite) Refusal(string command) => (Bash(command).Denied, Bash(command).Rewrite);

    private static GuardVerdict Bash(string command) => Inspect("Bash", "command", command);

    private static GuardVerdict Inspect(string tool, string key, string value, string? cwd = null) =>
        ToolGuard.Inspect(tool, new JsonObject { [key] = value }, cwd ?? Fixtures.RepositoryRoot);
}

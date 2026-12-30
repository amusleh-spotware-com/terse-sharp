using System.Text.Json.Nodes;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class GuardScopeTests : IDisposable
{
    private readonly DirectoryInfo plain = Directory.CreateTempSubdirectory("terse-guard-scope-");

    private string Outside => plain.FullName.Replace('\\', '/');

    public void Dispose() => plain.Delete(recursive: true);

    [Theory]
    [InlineData("git add a.txt && git commit -F - <<'EOF' && git push\nfix: x\n\ndotnet build\nEOF")]
    [InlineData("git commit -F - <<'EOF' ; git push\nfix: x\n\ndotnet test\nEOF")]
    [InlineData("git add . && git commit -F - <<'EOF'\nfix: x\n\ndotnet build\nEOF")]
    [InlineData("git commit -F - <<'EOF' && bash build.sh\nfix: x\n\ndotnet build\nEOF")]
    [InlineData("git commit -F - <<'EOF' | tail -3\nfix: x\n\ndotnet build\nEOF")]
    [InlineData("git commit -F - <<'EOF' && git push && echo \"pushed it\"\nfix: x\n\ndotnet build\nEOF")]
    [InlineData("git commit -F - <<'EOF'\ndotnet build\ndon't '<<' here\nEOF\ngit push")]
    [InlineData("git commit -q -F - <<'EOF' && git push\nfix: a quoted '<<' and \"it\"\n\ngit log is served by history; `cat x.cs` too\nEOF")]
    public void Guard_ForAMessageHeredocGitReads_NeverJudgesItsBodyAsCommands(string command)
    {
        var verdict = Bash(command);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("git commit -F - <<'EOF' && dotnet build\nfix: x\nEOF")]
    [InlineData("git commit -F - <<'EOF' && git push\nfix: x\nEOF\ndotnet build")]
    [InlineData("git commit -F - <<EOF && git push\n$(dotnet build)\nEOF")]
    [InlineData("git commit -F - <<'EOF' && bash <<'X'\nfix: x\nEOF\ndotnet build\nX")]
    [InlineData("bash <<'EOF' && git push\ndotnet build\nEOF")]
    [InlineData("git stripspace <<'EOF' | bash\ndotnet build\nEOF")]
    [InlineData("git stripspace <<'EOF' |bash\ndotnet build\nEOF")]
    [InlineData("git stripspace <<'EOF'|sh\ndotnet build\nEOF")]
    [InlineData("git stripspace <<'EOF' |&bash\ndotnet build\nEOF")]
    [InlineData("git stripspace <<'EOF' 2>&1 | sh\ndotnet build\nEOF")]
    [InlineData("git bisect run bash <<'EOF'\ndotnet build\nEOF")]
    [InlineData("git submodule foreach sh <<'EOF'\ndotnet build\nEOF")]
    [InlineData("# ; git commit -F - <<'EOF' && git push\ndotnet build\nEOF")]
    public void Guard_ForAReadBesideAHeredocOrInOneTheShellRuns_StillDeniesItWhole(string command)
    {
        var verdict = Bash(command);

        Assert.True(verdict.Denied, command);
        Assert.Null(verdict.Rewrite);
    }

    [Theory]
    [InlineData("cd OUT && { cat a.txt; tail -3 b.log; }")]
    [InlineData("cd OUT && (cat a.txt; ls b)")]
    [InlineData("cd OUT; ls a; F=$(git grep -l x)")]
    [InlineData("cd OUT || exit 1; ls a; echo ${X}")]
    [InlineData("cd OUT && for f in *; do echo $(date) $f; done; ls a")]
    [InlineData("cd OUT\nls a\ndiff <(cat a.txt) <(cat b.txt)")]
    public void Guard_ForALeadingCdOutOfTheTreeBeforeAGroupOrASubstitution_JudgesTheRestThere(string template)
    {
        var verdict = Bash(template);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("cd OUT && (cd ROOT; cat README.md)")]
    [InlineData("cd OUT && { cd ROOT && cat README.md; }")]
    [InlineData("(cd OUT); cat README.md")]
    [InlineData("if true; then cd OUT; fi; echo $(date); cat README.md")]
    [InlineData("cd OUT & echo $(date); cat README.md")]
    [InlineData("cd OUT | true; echo $(date); cat README.md")]
    [InlineData("cd OUT-missing; echo $(date); cat README.md")]
    public void Guard_ForACdInsideAConstructOrOneThatMayNotMoveTheShell_KeepsJudgingInTheTree(string template) =>
        Assert.True(Bash(template).Denied, template);

    [Fact]
    public void Routing_ForAReadInAGroupAfterACdIntoTheTree_NamesTheFileFromTheWorkspace() =>
        Assert.StartsWith("read_text path=\"src/notes.md\"", Bash("cd src && { cat notes.md; }").Routing, StringComparison.Ordinal);

    [Theory]
    [InlineData("grep -rn section src", "search_text query=\"section\" glob=\"src\"")]
    [InlineData("grep -rn section", "search_text query=\"section\"")]
    [InlineData("grep -R section .", "search_text query=\"section\"")]
    [InlineData("rg \"a <b\"", "search_text query=\"a <b\"")]
    [InlineData("rg section tests", "search_text query=\"section\" glob=\"tests\"")]
    [InlineData("cd src && grep -rn section", "search_text query=\"section\" glob=\"src\"")]
    public void Guard_ForARecursiveSearchOfABareFolderOrOfTheWorkingDirectory_DeniesItNamingTheSearch(string command, string routing)
    {
        var verdict = Bash(command);

        Assert.True(verdict.Denied, command);
        Assert.Equal(routing, verdict.Routing);
    }

    [Theory]
    [InlineData("grep -rn section terse-no-such-folder")]
    [InlineData("grep -rn section .git")]
    [InlineData("grep -rn section src > OUT/hits.txt")]
    [InlineData("gh run list | grep -rn section")]
    [InlineData("cd OUT && grep -rn section docs")]
    [InlineData("rg section < OUT/a.log")]
    [InlineData("rg -n section <OUT/a.log")]
    [InlineData("rg --version")]
    [InlineData("grep section")]
    public void Guard_ForASearchThatNamesNoServedFolder_StillAllowsIt(string template)
    {
        var verdict = Bash(template);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("Write", "Program.cs")]
    [InlineData("Write", "Probe.csproj")]
    [InlineData("Edit", "Program.cs")]
    public void Guard_ForAWriteIntoAFolderNotCreatedYetOutsideEveryDotNetTree_AllowsIt(string tool, string name)
    {
        var verdict = Built(tool, Path.Combine(plain.FullName, "probe", "src", name));

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Fact]
    public void Guard_ForAWriteIntoAFolderNotCreatedYetInsideADotNetTree_StillDeniesItAndNamesWriteText()
    {
        var verdict = Built("Write", Path.Combine(Fixtures.RepositoryRoot, "src", "terse-not-there-yet", "Blob.cs"));

        Assert.True(verdict.Denied);
        Assert.StartsWith("write_text path=\"", verdict.Routing, StringComparison.Ordinal);
        Assert.Contains(" force=true", verdict.Routing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("cat > OUT/Probe.csproj <<'EOF'\n<Project Sdk=\"Microsoft.NET.Sdk\" />\nEOF\ncat > OUT/Program.cs <<'EOF'\nSystem.Console.WriteLine(1);\nEOF")]
    [InlineData("mkdir -p OUT/probe && cat > OUT/probe/Probe.cs <<'EOF'\nclass A;\nEOF")]
    [InlineData("cd OUT && cat > Probe.cs <<'EOF'\nclass A;\nEOF")]
    [InlineData("cd OUT && { cat Foo.cs; }")]
    public void Guard_ForAShellWriteOfDotNetSourceOutsideEveryDotNetTree_AllowsIt(string template)
    {
        var verdict = Bash(template);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("cat src/A.cs > OUT/B.cs")]
    [InlineData("cat > OUT/B.cs < src/A.cs")]
    [InlineData("cat *.cs > OUT/all.cs")]
    [InlineData("cat > ROOT/src/terse-not-there-yet/A.cs <<'EOF'\nclass A;\nEOF")]
    [InlineData("cat > $TERSE_GUARD_NO_SUCH_VARIABLE/A.cs <<'EOF'\nclass A;\nEOF")]
    [InlineData("cd $TERSE_GUARD_NO_SUCH_VARIABLE; cat > A.cs <<'EOF'\nclass A;\nEOF")]
    [InlineData("cat > OUT/A.cs <<EOF\n$(dotnet build)\nEOF")]
    public void Guard_ForAShellWriteThatReadsSourceOrMayLandInADotNetTree_StillDeniesIt(string template) =>
        Assert.True(Bash(template).Denied, template);

    [Fact]
    public async Task Guard_ForAShellWriteBesideAScratchProject_AllowsIt()
    {
        await File.WriteAllTextAsync(Path.Combine(plain.FullName, "Probe.csproj"), "<Project />", TestContext.Current.CancellationToken);

        var verdict = Bash("cat > OUT/Program.cs <<'EOF'\nclass A;\nEOF");

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Fact]
    public async Task Guard_ForAWriteBesideAProjectOutsideTheTempFolder_DeniesItAndNamesTheWriteThatWorksThere()
    {
        var other = OtherTree.Create("terse-guard-scope-");

        try
        {
            await File.WriteAllTextAsync(Path.Combine(other.FullName, "Probe.csproj"), "<Project />", TestContext.Current.CancellationToken);

            var verdict = Built("Write", Path.Combine(other.FullName, "Program.cs"));

            Assert.True(verdict.Denied);
            Assert.StartsWith("write_text path=\"", verdict.Routing, StringComparison.Ordinal);
        }
        finally
        {
            other.Delete(recursive: true);
        }
    }

    private GuardVerdict Bash(string template) => ToolGuard.Inspect(
        "Bash",
        new JsonObject
        {
            ["command"] = template
                .Replace("OUT", Outside, StringComparison.Ordinal)
                .Replace("ROOT", Fixtures.RepositoryRoot.Replace('\\', '/'), StringComparison.Ordinal),
        },
        Fixtures.RepositoryRoot);

    private static GuardVerdict Built(string tool, string path) => ToolGuard.Inspect(tool, new JsonObject { ["file_path"] = path });
}

using System.Text.Json.Nodes;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class GuardWrapperTests : IDisposable
{
    private readonly DirectoryInfo plain = Directory.CreateTempSubdirectory("terse-wrapper-front-");

    public void Dispose() => plain.Delete(recursive: true);

    [Theory]
    [InlineData("bash -c 'dotnet build'", "build")]
    [InlineData("bash -lc \"dotnet test\"", "run_tests")]
    [InlineData("bash -euo pipefail -c 'dotnet build'", "build")]
    [InlineData("sh -c 'dotnet clean'", "clean")]
    [InlineData("(bash -c 'dotnet build')", "build")]
    [InlineData("bash -c 'dotnet build' | tail -5", "build")]
    [InlineData("bash -c 'cd SERVED && dotnet build'", "build")]
    [InlineData("bash -c \"cd \\\"SERVED\\\" && dotnet build\"", "build")]
    [InlineData("bash -c \"env -C SERVED dotnet test\"", "run_tests")]
    [InlineData("cd PLAIN && bash -c 'cd SERVED && dotnet build'", "build")]
    [InlineData("env -C SERVED dotnet build", "build")]
    [InlineData("env --chdir=SERVED dotnet build", "build")]
    [InlineData("env -i VAR=1 dotnet build", "build")]
    [InlineData("cd PLAIN && env -C SERVED dotnet build", "build")]
    [InlineData("command dotnet build", "build")]
    [InlineData("cd PLAIN && command cd SERVED && dotnet build", "build")]
    [InlineData("cd PLAIN && builtin cd SERVED && dotnet build", "build")]
    [InlineData("env CI=1 \\\n  dotnet build", "build")]
    [InlineData("bash \\\n  -c 'dotnet build'", "build")]
    [InlineData("# note \\\nbash -c 'dotnet build'", "build")]
    [InlineData("env env env dotnet build", "build")]
    [InlineData("D=SERVED; env -C $D dotnet build", "build")]
    [InlineData("D=src; env FOO=1 cat $D/notes.txt", "read_text path=\"src/notes.txt\"")]
    [InlineData("export P=src/notes.txt; sh -c 'cat \"$P\"'", "read_text path=\"src/notes.txt\"")]
    [InlineData("for f in /tmp/scan/a src/notes.txt; do env LC_ALL=C cat $f; done", "read_text path=\"src/notes.txt\"")]
    public void Guard_ForAReplacedCommandBehindAShellScriptOrAPrefix_DeniesItWithItsCall(string template, string call)
    {
        var verdict = Bash(template);

        Assert.True(verdict.Denied, template);
        Assert.StartsWith(call, verdict.Routing, StringComparison.Ordinal);
        Assert.Null(verdict.Rewrite);
    }

    [Fact]
    public void Guard_ForAVariableNamedLikeTheDriveInItsValue_StillReadsTheValue()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "only a Windows path starts with a drive letter");

        var drive = Fixtures.RepositoryRoot[..1];
        var verdict = Bash($"{drive}=SERVED; env -C ${drive} dotnet build");

        Assert.True(verdict.Denied);
        Assert.StartsWith("build", verdict.Routing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("bash build.sh")]
    [InlineData("bash -c 'npm ci && npm test'")]
    [InlineData("bash -c 'dotnet restore'")]
    [InlineData("bash -c 'cd PLAIN && dotnet build'")]
    [InlineData("cd PLAIN && bash -c 'dotnet build'")]
    [InlineData("cd PLAIN && command dotnet build")]
    [InlineData("env -C PLAIN dotnet build")]
    [InlineData("env FOO=1 npm test")]
    [InlineData("env | sort")]
    [InlineData("command -v dotnet")]
    [InlineData("echo env dotnet build")]
    [InlineData("while :; do bash -c 'sleep 5'; done")]
    [InlineData("D=/tmp/scan; env FOO=1 tail -5 $D/out.log")]
    [InlineData("D=/tmp/scan; command tail -5 $D/out.log")]
    [InlineData("export L=/tmp/scan/a.log; sh -c 'grep -c x \"$L\"'")]
    [InlineData("for f in /tmp/scan/a /tmp/scan/b; do env LC_ALL=C wc -l $f; done")]
    [InlineData("D=/tmp/scan; cd $D && env -C sub cat a.log")]
    [InlineData("cd /tmp/terse-no-such-folder && sh -c 'cat a.log; cat b.log'")]
    [InlineData("ssh host \\\n  bash -c 'cd /src && dotnet build'")]
    [InlineData("kubectl exec web -- \\\n  bash -c 'dotnet test'")]
    [InlineData("ssh host \\\n  env CI=1 dotnet build")]
    [InlineData("bash -c 'ssh host \\\n  dotnet build'")]
    public void Guard_ForAScriptOrAPrefixAroundWhatNothingReplaces_AllowsIt(string template)
    {
        var verdict = Bash(template);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("bash -c \"cd $TERSE_GUARD_NO_SUCH_VARIABLE && dotnet build\"")]
    [InlineData("bash -c 'cat \"$1\"' _ notes.txt")]
    [InlineData("bash -c 'dotnet build")]
    [InlineData("env FOO=1 tail -5 $TERSE_GUARD_NO_SUCH_VARIABLE/out.log")]
    [InlineData("sh -c 'cat \"$TERSE_GUARD_NO_SUCH_VARIABLE\"'")]
    [InlineData("L=a.log; L=b.log; env FOO=1 cat $L")]
    [InlineData("bash -c 'for p in a b; do dotnet build $p; done'")]
    public void Guard_ForAScriptThatCannotBeRead_LeavesItAlone(string command)
    {
        var verdict = Bash(command);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("env ")]
    [InlineData("command ")]
    [InlineData("env A=1 ")]
    public void Guard_ForAPrefixRepeatedThousandsOfTimes_AnswersAndLeavesItAlone(string prefix)
    {
        var verdict = Bash(string.Concat(Enumerable.Repeat(prefix, 6000)) + "dotnet build");

        Assert.False(verdict.Denied, verdict.Routing);
    }

    [Fact]
    public void Guard_ForThousandsOfAssignmentsBehindOneEnv_StillDeniesTheBuild()
    {
        var verdict = Bash("env " + string.Concat(Enumerable.Repeat("A=1 ", 6000)) + "dotnet build");

        Assert.True(verdict.Denied);
        Assert.Equal("build", verdict.Routing);
    }

    [Fact]
    public void Guard_ForAReplacedScriptBesideOtherCommands_DeniesTheWholeAndNamesThePartToLeaveOut()
    {
        var verdict = Bash("npm ci; bash -c 'dotnet build'; npm test");

        Assert.True(verdict.Denied);
        Assert.Null(verdict.Rewrite);
        Assert.Equal("build  |  re-issue the command in Bash without 'bash -c 'dotnet build'', everything else unchanged", verdict.Routing);
        Assert.Contains("NO part of the command ran", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_ForAScriptThatIsReplacedInPart_SaysNothingRanInsteadOfClaimingTheRestDid()
    {
        var verdict = Bash("bash -c 'npm ci; dotnet build; npm test'");

        Assert.True(verdict.Denied);
        Assert.Null(verdict.Rewrite);
        Assert.Equal("build", verdict.Routing);
        Assert.Contains("NOTHING in this command ran", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("the rest of it RAN", verdict.Reason, StringComparison.Ordinal);
    }

    private GuardVerdict Bash(string template) =>
        ToolGuard.Inspect("Bash", new JsonObject { ["command"] = Placed(template) }, Fixtures.RepositoryRoot);

    private string Placed(string template) => template
        .Replace("SERVED", Fixtures.RepositoryRoot.Replace('\\', '/'), StringComparison.Ordinal)
        .Replace("PLAIN", plain.FullName.Replace('\\', '/'), StringComparison.Ordinal);
}

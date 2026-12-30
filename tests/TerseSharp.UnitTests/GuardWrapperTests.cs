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
    public void Guard_ForAReplacedCommandBehindAShellScriptOrAPrefix_DeniesItWithItsCall(string template, string call)
    {
        var verdict = Bash(template);

        Assert.True(verdict.Denied, template);
        Assert.StartsWith(call, verdict.Routing, StringComparison.Ordinal);
        Assert.Null(verdict.Rewrite);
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
    public void Guard_ForAScriptOrAPrefixAroundWhatNothingReplaces_AllowsIt(string template)
    {
        var verdict = Bash(template);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("bash -c \"cd $TERSE_GUARD_NO_SUCH_VARIABLE && dotnet build\"")]
    [InlineData("bash -c 'cat \"$1\"' _ notes.txt")]
    [InlineData("bash -c 'dotnet build")]
    public void Guard_ForAScriptThatCannotBeRead_LeavesItAlone(string command)
    {
        var verdict = Bash(command);

        Assert.False(verdict.Denied, verdict.Reason);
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

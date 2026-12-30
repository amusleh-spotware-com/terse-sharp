using System.Text.Json.Nodes;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class GuardReissueTests
{
    private const string Build = "build";
    private const string Pipeline = " is one pipeline, so its later stages are not listed - do their part from the call's answer";
    private const string Listed = "  |  not replaced, re-issue each in Bash as it stands: ";

    [Theory]
    [InlineData("git add a && dotnet build | sort -o snap.txt", "dotnet build | sort -o snap.txt", "  then re-issue the allowed remainder in Bash: git add a")]
    [InlineData("git add a && dotnet build | tee out.txt", "dotnet build | tee out.txt", "  then re-issue the allowed remainder in Bash: git add a")]
    [InlineData("npm test && dotnet build | sort -o snap.txt && npm run x", "dotnet build | sort -o snap.txt", "  then re-issue the allowed remainder in Bash, only if the replaced part before it held: npm test && npm run x")]
    [InlineData("npm run a; { dotnet build | sort -o x.txt; }", "dotnet build | sort -o x.txt", Listed + "npm run a")]
    [InlineData("npm test; dotnet build | while read f; do rm $f; done", "dotnet build | while read f; do rm $f; done", Listed + "npm test")]
    [InlineData("dotnet build | { read x; echo $x; } | sort -o x.txt; npm test $(date)", "dotnet build | { read x; echo $x; } | sort -o x.txt", Listed + "npm test $(date)")]
    public void Routing_ForAPipelineWhoseReplacedReadFedAnotherCommand_NamesItWholeAndNeverItsLaterStageAlone(string command, string pipeline, string remainder)
    {
        var verdict = Bash(command);

        Assert.True(verdict.Denied, command);
        Assert.Null(verdict.Rewrite);
        Assert.Equal(Build + "  |  '" + pipeline + "'" + Pipeline + remainder, verdict.Routing);
    }

    [Fact]
    public void Routing_ForAPartWrittenOverTwoLines_ListsItAsOneLine()
    {
        var verdict = Bash("dotnet build; npm run a \\\n --flag");

        Assert.Null(verdict.Rewrite);
        Assert.Equal(Build + Listed + "npm run a  --flag", verdict.Routing);
    }

    [Theory]
    [InlineData("sort -o snap.txt")]
    [InlineData("sort | tee out.txt")]
    [InlineData("uniq - out.txt")]
    [InlineData("git apply")]
    [InlineData("sh")]
    [InlineData("xargs rm -f")]
    [InlineData("awk '{print > \"out.txt\"}'")]
    [InlineData("awk -i inplace '{print}'")]
    [InlineData("sudo tee x.conf")]
    [InlineData("dd of=snap.patch")]
    [InlineData("python apply.py")]
    [InlineData("gh pr comment 5 -F -")]
    [InlineData("sort 2>/dev/null -o snap.txt")]
    public void Guard_ForABatchWhoseReplacedPipelineWritesThroughALaterStage_DeniesItWholeInsteadOfDroppingTheWrite(string stage)
    {
        var verdict = Bash("npm test; dotnet build | " + stage);

        Assert.True(verdict.Denied, stage);
        Assert.Null(verdict.Rewrite);
        Assert.Contains("NO part of the command ran", verdict.Reason, StringComparison.Ordinal);
        Assert.Equal(Build + "  |  'dotnet build | " + stage + "'" + Pipeline + Listed + "npm test", verdict.Routing);
    }

    [Theory]
    [InlineData("npm test; dotnet build | sort -rn 2>/dev/null")]
    [InlineData("npm test; dotnet build | sort > snap.txt")]
    [InlineData("npm test; dotnet build | awk '{print $1}'")]
    [InlineData("npm test; dotnet build | grep -c foo 2>/dev/null")]
    [InlineData("npm test; dotnet build | jq .")]
    [InlineData("npm test; dotnet build | sed -n 1,5p | head -3")]
    public void Guard_ForABatchWhoseReplacedPipelineOnlyPrints_StillRunsTheRestWithoutIt(string command) =>
        Assert.Equal("npm test", Bash(command).Rewrite);

    [Theory]
    [InlineData("cd web && npm run a; npm run b; npm run c; npm run d; npm run e; npm run f; dotnet build --short", "dotnet build --short", "")]
    [InlineData("cd web && { npm run a; dotnet build; }; npm run b", "dotnet build", ", and keep each && and || condition on it")]
    [InlineData("f() { npm run a; dotnet build; }; f", "dotnet build", "")]
    [InlineData("(npm run a; dotnet build)", "dotnet build", "")]
    [InlineData("( cd web; dotnet build; npm test ) 2>&1; npm run b", "dotnet build", "")]
    [InlineData("{ dotnet build; npm run a; } 2>/dev/null", "dotnet build", "")]
    [InlineData("{ dotnet build; npm run a; } 2>>err.log", "dotnet build", "")]
    [InlineData("{ dotnet build; npm run a; } >&2", "dotnet build", "")]
    [InlineData("{ dotnet build; npm run a; } > /dev/null", "dotnet build", "")]
    [InlineData("{ dotnet build; npm run a; } &> /dev/null", "dotnet build", "")]
    [InlineData("for f in a b; do dotnet build; npm run $f; done; npm run b", "dotnet build", "")]
    [InlineData("if true; then dotnet build; npm run a; fi; npm run b", "dotnet build", "")]
    [InlineData("while npm run a; do dotnet build; done", "dotnet build", "")]
    [InlineData("npm test; for f in a b; do npm run $f && dotnet build; done", "dotnet build", ", and keep each && and || condition on it")]
    [InlineData("if dotnet build; then npm run a; fi", "dotnet build", ", and keep the if, while or until condition on it")]
    public void Routing_ForAScriptTooLongOrTooEntangledToList_NamesOnlyWhatToLeaveOut(string command, string replaced, string condition)
    {
        var verdict = Bash(command);

        Assert.True(verdict.Denied, command);
        Assert.Equal("build  |  re-issue the command in Bash without '" + replaced + "', everything else unchanged" + condition, verdict.Routing);
    }

    [Theory]
    [InlineData("{ dotnet build; npm run a; } | sort -o x.txt", Build)]
    [InlineData("(dotnet build; npm run a) > x.txt", Build)]
    [InlineData("{ dotnet build; npm run a; } | git apply", Build)]
    [InlineData("{ dotnet build; npm run a; } >> x.txt 2>&1", Build)]
    [InlineData("{ dotnet build; npm run a; } 1> x.txt", Build)]
    [InlineData("{ dotnet build; npm run a; } &> x.txt", Build)]
    [InlineData("{ dotnet build; npm run a; } &>> x.txt", Build)]
    [InlineData("{ dotnet build; npm run a; } &> $TERSE_GUARD_NO_SUCH_LOG", Build)]
    [InlineData("for f in a b; do dotnet build; done | sort -o x.txt", Build)]
    [InlineData("{ dotnet build; npm run a; } | tee notes.txt", "build")]
    public void Routing_ForABlockThatPassesAReplacedReadOn_NamesTheWholeBlockAndNeverSaysToRunItWithoutTheRead(string command, string call)
    {
        var alone = Bash(command);
        var followed = Bash(command + "; npm run b $(date)");

        Assert.Equal(call + "  |  '" + command + "' passes the replaced output on, so none of it is listed - redo it from the call's answer", alone.Routing);
        Assert.Equal(alone.Routing + Listed + "npm run b $(date)", followed.Routing);
    }

    [Fact]
    public void Routing_ForAGroupedReadPipedOn_NamesItWithBothBrackets() =>
        Assert.Equal(Build + "  |  '(dotnet build) | sh'" + Pipeline + Listed + "npm run a", Bash("npm run a; (dotnet build) | sh").Routing);

    [Fact]
    public void Routing_ForFiveUnreplacedSegments_StillListsEachOfThem() =>
        Assert.Equal(
            "build" + Listed + "npm run a  |  npm run b  |  npm run c  |  npm run d  |  npm run e $(date)",
            Bash("npm run a; npm run b; npm run c; npm run d; dotnet build; npm run e $(date)").Routing);

    [Theory]
    [InlineData("{ dotnet test; npm run b; }", "run_tests" + Listed + "npm run b")]
    [InlineData("cd src && { cat notes.md; }", "read_text path=\"src/notes.md\"")]
    [InlineData("(cd web; dotnet build)", "build")]
    [InlineData("for f in a b; do echo $f; dotnet build; done", "build")]
    [InlineData("npm run b; while read f; do dotnet build; done", "build" + Listed + "npm run b")]
    public void Routing_ForAGroupAroundAReplacedRead_NeverListsABracketAsACommand(string command, string routing) =>
        Assert.Equal(routing, Bash(command).Routing);

    private static GuardVerdict Bash(string command) =>
        ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);
}

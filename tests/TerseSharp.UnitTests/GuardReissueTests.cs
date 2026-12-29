using System.Text.Json.Nodes;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class GuardReissueTests
{
    private const string Diff = "diff_symbols staged=true";
    private const string Pipeline = " is one pipeline, so its later stages are not listed - do their part from the call's answer";
    private const string Listed = "  |  not replaced, re-issue each in Bash as it stands: ";

    [Theory]
    [InlineData("git add a && git diff --cached | sort -o snap.txt", "git diff --cached | sort -o snap.txt", "  then re-issue the allowed remainder in Bash: git add a")]
    [InlineData("git add a && git diff --cached | tee out.txt", "git diff --cached | tee out.txt", "  then re-issue the allowed remainder in Bash: git add a")]
    [InlineData("npm test && git diff --cached | sort -o snap.txt && npm run x", "git diff --cached | sort -o snap.txt", "  then re-issue the allowed remainder in Bash, only if the replaced part before it held: npm test && npm run x")]
    [InlineData("npm run a; { git diff --cached | sort -o x.txt; }", "git diff --cached | sort -o x.txt", Listed + "npm run a")]
    [InlineData("npm test; git diff --cached | while read f; do rm $f; done", "git diff --cached | while read f; do rm $f; done", Listed + "npm test")]
    [InlineData("git diff --cached | { read x; echo $x; } | sort -o x.txt; npm test $(date)", "git diff --cached | { read x; echo $x; } | sort -o x.txt", Listed + "npm test $(date)")]
    public void Routing_ForAPipelineWhoseReplacedReadFedAnotherCommand_NamesItWholeAndNeverItsLaterStageAlone(string command, string pipeline, string remainder)
    {
        var verdict = Bash(command);

        Assert.True(verdict.Denied, command);
        Assert.Null(verdict.Rewrite);
        Assert.Equal(Diff + "  |  '" + pipeline + "'" + Pipeline + remainder, verdict.Routing);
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
        var verdict = Bash("npm test; git diff --cached | " + stage);

        Assert.True(verdict.Denied, stage);
        Assert.Null(verdict.Rewrite);
        Assert.Contains("NO part of the command ran", verdict.Reason, StringComparison.Ordinal);
        Assert.Equal(Diff + "  |  'git diff --cached | " + stage + "'" + Pipeline + Listed + "npm test", verdict.Routing);
    }

    [Theory]
    [InlineData("npm test; git diff --cached | sort -rn 2>/dev/null")]
    [InlineData("npm test; git diff --cached | sort > snap.txt")]
    [InlineData("npm test; git diff --cached | awk '{print $1}'")]
    [InlineData("npm test; git diff --cached | grep -c foo 2>/dev/null")]
    [InlineData("npm test; git diff --cached | jq .")]
    [InlineData("npm test; git diff --cached | sed -n 1,5p | head -3")]
    public void Guard_ForABatchWhoseReplacedPipelineOnlyPrints_StillRunsTheRestWithoutIt(string command) =>
        Assert.Equal("npm test", Bash(command).Rewrite);

    [Theory]
    [InlineData("cd web && npm run a; npm run b; npm run c; npm run d; npm run e; npm run f; git status --short", "git status --short", "")]
    [InlineData("cd web && { npm run a; git status; }; npm run b", "git status", ", and keep each && and || condition on it")]
    [InlineData("f() { npm run a; git status; }; f", "git status", "")]
    [InlineData("(npm run a; git status)", "git status", "")]
    [InlineData("( cd web; git status; npm test ) 2>&1; npm run b", "git status", "")]
    [InlineData("{ git status; npm run a; } 2>/dev/null", "git status", "")]
    [InlineData("{ git status; npm run a; } 2>>err.log", "git status", "")]
    [InlineData("{ git status; npm run a; } >&2", "git status", "")]
    [InlineData("{ git status; npm run a; } > /dev/null", "git status", "")]
    [InlineData("{ git status; npm run a; } &> /dev/null", "git status", "")]
    [InlineData("for f in a b; do git status; npm run $f; done; npm run b", "git status", "")]
    [InlineData("if true; then git status; npm run a; fi; npm run b", "git status", "")]
    [InlineData("while npm run a; do git status; done", "git status", "")]
    [InlineData("npm test; for f in a b; do npm run $f && git status; done", "git status", ", and keep each && and || condition on it")]
    [InlineData("if git status; then npm run a; fi", "git status", ", and keep the if, while or until condition on it")]
    [InlineData("git status; npm run a \\\n  --flag", "git status", "")]
    public void Routing_ForAScriptTooLongOrTooEntangledToList_NamesOnlyWhatToLeaveOut(string command, string replaced, string condition)
    {
        var verdict = Bash(command);

        Assert.True(verdict.Denied, command);
        Assert.Equal("changed_files  |  re-issue the command in Bash without '" + replaced + "', everything else unchanged" + condition, verdict.Routing);
    }

    [Theory]
    [InlineData("{ git diff --cached; npm run a; } | sort -o x.txt", Diff)]
    [InlineData("(git diff --cached; npm run a) > x.txt", Diff)]
    [InlineData("{ git diff --cached; npm run a; } | git apply", Diff)]
    [InlineData("{ git diff --cached; npm run a; } >> x.txt 2>&1", Diff)]
    [InlineData("{ git diff --cached; npm run a; } 1> x.txt", Diff)]
    [InlineData("{ git diff --cached; npm run a; } &> x.txt", Diff)]
    [InlineData("{ git diff --cached; npm run a; } &>> x.txt", Diff)]
    [InlineData("{ git diff --cached; npm run a; } &> $TERSE_GUARD_NO_SUCH_LOG", Diff)]
    [InlineData("for f in a b; do git diff --cached; done | sort -o x.txt", Diff)]
    [InlineData("{ git status; npm run a; } | tee notes.txt", "changed_files")]
    public void Routing_ForABlockThatPassesAReplacedReadOn_NamesTheWholeBlockAndNeverSaysToRunItWithoutTheRead(string command, string call)
    {
        var alone = Bash(command);
        var followed = Bash(command + "; npm run b $(date)");

        Assert.Equal(call + "  |  '" + command + "' passes the replaced output on, so none of it is listed - redo it from the call's answer", alone.Routing);
        Assert.Equal(alone.Routing + Listed + "npm run b $(date)", followed.Routing);
    }

    [Fact]
    public void Routing_ForAGroupedReadPipedOn_NamesItWithBothBrackets() =>
        Assert.Equal(Diff + "  |  '(git diff --cached) | sh'" + Pipeline + Listed + "npm run a", Bash("npm run a; (git diff --cached) | sh").Routing);

    [Fact]
    public void Routing_ForFiveUnreplacedSegments_StillListsEachOfThem() =>
        Assert.Equal(
            "changed_files" + Listed + "npm run a  |  npm run b  |  npm run c  |  npm run d  |  npm run e $(date)",
            Bash("npm run a; npm run b; npm run c; npm run d; git status; npm run e $(date)").Routing);

    [Theory]
    [InlineData("{ cat README.md; npm run b; }", "read_text path=\"README.md\"" + Listed + "npm run b")]
    [InlineData("cd src && { cat notes.md; }", "read_text path=\"src/notes.md\"")]
    [InlineData("(cd web; git status)", "changed_files")]
    [InlineData("for f in a b; do echo $f; git status; done", "changed_files")]
    [InlineData("npm run b; while read f; do git status; done", "changed_files" + Listed + "npm run b")]
    public void Routing_ForAGroupAroundAReplacedRead_NeverListsABracketAsACommand(string command, string routing) =>
        Assert.Equal(routing, Bash(command).Routing);

    private static GuardVerdict Bash(string command) =>
        ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);
}

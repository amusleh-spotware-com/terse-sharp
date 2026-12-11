using System.Text.Json.Nodes;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class ToolGuardBindingTests
{
    private static readonly string Scratch = Path.Combine(Path.GetTempPath(), "terse-guard-scratch").Replace('\\', '/');

    [Theory]
    [InlineData("cat {/tmp/terse-x,/tmp/terse-y/Leak.cs}")]
    [InlineData("head -n 3 /tmp/terse-x.{txt,cs}")]
    [InlineData("cat /tmp/terse-{a,b}/{notes.md,Leak.cs}")]
    public void Guard_ForABraceListOneOfWhoseAlternativesIsDotNetSourceOutsideTheTree_DeniesItAsSource(string command)
    {
        var verdict = Judge(command);

        Assert.True(verdict.Denied, command);
        Assert.Contains("is C#/.NET source", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Glob", "pattern", "**/*.{cs,razor}")]
    [InlineData("Grep", "glob", "*.{json,cs}")]
    public void Inspect_ForABuiltInWhoseBraceGlobListsDotNetSource_Denies(string tool, string key, string value) =>
        Assert.True(ToolGuard.Inspect(tool, new JsonObject { [key] = value }).Denied, value);

    [Theory]
    [InlineData("cat {/tmp/terse-x,/tmp/terse-y/notes.md}")]
    [InlineData("ls /tmp/terse-{a,b}")]
    [InlineData("echo {a,b}.cs")]
    public void Guard_ForABraceListNoReadAlternativeOfWhichIsDotNetSourceOutsideTheTree_StillAllowsIt(string command) =>
        Assert.False(Judge(command).Denied, command);

    [Fact]
    public void Inspect_ForAGlobWhoseBraceListNamesNoDotNetSource_StillAllows() =>
        Assert.False(ToolGuard.Inspect("Glob", new JsonObject { ["pattern"] = "**/*.{json,yml}" }).Denied);

    [Theory]
    [InlineData("printf -v f README.md; cat \"$f\"")]
    [InlineData("cat \"$f\"")]
    [InlineData("cat \"$f\" /tmp/terse-x")]
    [InlineData("grep -n FAIL \"$f\"")]
    public void Guard_ForATextReadOfABareVariableNoLiteralBinds_DeniesItNamingTheVariable(string command)
    {
        var verdict = Judge(command);

        Assert.True(verdict.Denied, command);
        Assert.True(ToolGuard.Unjudged(verdict), verdict.Reason);
    }

    [Theory]
    [InlineData("read f; cat \"$f\"")]
    [InlineData(". /tmp/terse-set.sh; cat \"$f\"")]
    public void Guard_ForABatchWhoseTextReadUsesAVariableABuiltinBinds_StripsTheReadFromWhatRuns(string command)
    {
        var verdict = Judge(command);

        Assert.True(verdict.Denied, command);
        Assert.DoesNotContain("cat", verdict.Rewrite ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_ForATextReadOfABracedVariableNoLiteralBinds_DeniesIt() =>
        Assert.True(Judge("cat \"${f}\"").Denied);

    [Fact]
    public void Guard_ForATextReadOfAVariableBoundToALiteralInsideTheTree_DeniesItLikeItsLiteral() =>
        Assert.True(Judge("LOG=build.log; tail -5 \"$LOG\"").Denied);

    [Theory]
    [InlineData("F=/tmp/terse-x.log; cat \"$F\"")]
    [InlineData("F=SCRATCH/x.log; tail -5 \"$F\"")]
    [InlineData("grep -n \"$pattern\" /tmp/terse-x.log")]
    [InlineData("for f in /tmp/terse-loop-a /tmp/terse-loop-b; do cat \"$f\"; done")]
    public void Guard_ForATextReadWhoseVariableIsALiteralOutsideTheTreeAPatternOrALoopWord_StillAllowsIt(string command) =>
        Assert.False(Judge(command).Denied, command);

    [Theory]
    [InlineData("L=SCRATCH/ci-windows.log; for f in \"$L\" SCRATCH/ci-ubuntu.log; do grep -n error \"$f\"; done")]
    [InlineData("L=SCRATCH; for f in \"$L/a.log\" \"$L/b.log\"; do tail -5 \"$f\"; done")]
    [InlineData("L=/tmp/terse-loop-a; for f in \"$L/a.log\" \"$L/b.log\"; do tail -5 \"$f\"; done")]
    public void Guard_ForALoopOverAVariableAssignedALiteralOutsideTheTreeBeforeIt_AllowsTheRead(string template)
    {
        var verdict = Judge(template);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("L=src; for f in \"$L/notes.md\"; do cat \"$f\"; done")]
    [InlineData("L=/tmp/terse-loop-a; L=src; for f in \"$L/notes.md\"; do cat \"$f\"; done")]
    [InlineData("L=/tmp/terse-loop-a; . /tmp/terse-set.sh; for f in \"$L/notes.md\"; do cat \"$f\"; done")]
    [InlineData("L=SCRATCH; for f in \"$L/a.log\" src/notes.md; do tail -5 \"$f\"; done")]
    public void Guard_ForALoopOverAVariableReassignedSourcedOrLandingInTheTree_StillDeniesTheRead(string template) =>
        Assert.True(Judge(template).Denied, template);

    [Theory]
    [InlineData("S=SCRATCH; for i in 1 2; do sed -i 's/a/b/' \"$S/r$i.py\"; done")]
    [InlineData("S=SCRATCH; for i in 1 2; do cat \"$S/r$i.log\"; done; python x & B=$!")]
    public void Guard_ForALoopOverAScratchVariableTheCommandAssignsBesideABackgroundJob_AllowsItInsteadOfCallingItUnassigned(string template)
    {
        var verdict = Judge(template);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Fact]
    public void Guard_ForALoopOverAnAssignedVariableLandingInTheTree_DeniesItNamingTheLiteralNotAnUnassignedVariable()
    {
        var verdict = Judge("S=src; for i in 1 2; do sed -i 's/a/b/' \"$S/r$i.md\"; done; python x & B=$!");

        Assert.True(verdict.Denied);
        Assert.False(ToolGuard.Unjudged(verdict), verdict.Reason);
    }

    [Fact]
    public void Guard_ForAStatementAfterACdIntoADirectoryThatDoesNotExist_StillJudgesItInTheTree() =>
        Assert.True(Judge("cd SCRATCH/terse-no-such-dir && python scan.py > smoke.out; grep -n x smoke.out").Denied);

    private static GuardVerdict Judge(string template) =>
        ToolGuard.Inspect("Bash", new JsonObject { ["command"] = template.Replace("SCRATCH", Scratch, StringComparison.Ordinal) }, Fixtures.RepositoryRoot);

    [Theory]
    [InlineData("L=/tmp/terse-loop-a; for f in a; do L=src; cat \"$L/notes.md\"; done")]
    [InlineData("L=/tmp/terse-loop-a; if true; then L=src; fi; cat \"$L/notes.md\"")]
    public void Guard_ForAReadOfAVariableAKeywordLedStatementReassigns_StillDeniesIt(string template) =>
        Assert.True(Judge(template).Denied, template);

    [Theory]
    [InlineData("L=/tmp/terse-loop-a; for f in a; do cat \"$L/x.log\"; done")]
    [InlineData("L=/tmp/terse-loop-a; cat \"$L/x.log\"")]
    public void Guard_ForAReadOfAVariableAssignedOnceOutsideTheTree_StillAllowsIt(string template) =>
        Assert.False(Judge(template).Denied, template);

    [Fact]
    public void Guard_ForABraceListWhoseSourceAlternativeLiesPastTheExpansionCapOutsideTheTree_DeniesIt()
    {
        var command = "cd /tmp/terse-x && cat {" + string.Join(',', Enumerable.Range(1, 32).Select(length => new string('a', length))) + ",Leak.c}s";

        Assert.True(Judge(command).Denied, command);
    }

    [Theory]
    [InlineData("cd /tmp/terse-x && cat {a,b.l}og")]
    [InlineData("cat /tmp/terse-x/{a.log,b.log,c.log}")]
    public void Guard_ForABraceListUnderTheExpansionCapNamingNoSourceOutsideTheTree_StillAllowsIt(string command) =>
        Assert.False(Judge(command).Denied, command);

    [Theory]
    [InlineData("S=\"SCRATCH\"\ncat > \"$S/probe.py\" <<'EOF'\nS <\nEOF")]
    [InlineData("S=\"SCRATCH\"\ncat > \"$S/probe.sh\" <<'EOF'\nS <\nEOF\nbash \"$S/probe.sh\"")]
    [InlineData("cat > SCRATCH/lease.sh <<'EOF'\ncat \"$L/$1.lock/x\"\nEOF")]
    [InlineData("mkdir -p SCRATCH && cat > SCRATCH/lease.sh <<'EOF'\ncat \"$L/$1.lock/holder\"\nsleep 5\nEOF\necho WROTE; ls -la SCRATCH/lease.sh")]
    public void Guard_ForAQuotedHeredocWrittenToAFileOutsideTheTree_NeverReadsItsBody(string template)
    {
        var verdict = Judge(template);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("cat > SCRATCH/lease.sh <<EOF\ncat \"$L/$1.lock/x\"\nEOF")]
    [InlineData("bash <<'EOF'\ncat \"$L/$1.lock/x\"\nEOF")]
    [InlineData("cat > SCRATCH/lease.sh <<'EOF'\ncat \"$L/$1.lock/x\"\nEOF\nbash SCRATCH/lease.sh")]
    [InlineData("cat > SCRATCH/lease.sh <<'EOF'\ncat \"$L/$1.lock/x\"\nEOF\nSCRATCH/lease.sh take")]
    [InlineData("S=SCRATCH/r.sh\ncat > \"$S\" <<'EOF'\ncat src/notes.md\nEOF\n\"$S\"")]
    [InlineData("go() { SCRATCH/r.sh; }\ncat > SCRATCH/r.sh <<'EOF'\ncat src/notes.md\nEOF\ngo")]
    [InlineData("function go { SCRATCH/r.sh; }\ncat > SCRATCH/r.sh <<'EOF'\ncat src/notes.md\nEOF\ngo")]
    [InlineData("cat > SCRATCH/r.sh <<'EOF'\ncat src/notes.md\nEOF\nsetsid SCRATCH/r.sh")]
    [InlineData("cat > src/lease.sh <<'EOF'\necho hi\nEOF")]
    [InlineData("# ; cat > SCRATCH/lease.sh <<'EOF'\ncat README.md\nEOF")]
    public void Guard_ForAHeredocTheShellExpandsOrRunsOrThatLandsInTheTree_StillDeniesIt(string template) =>
        Assert.True(Judge(template).Denied, template);

    [Theory]
    [InlineData("cat > SCRATCH/r.sh <<'EOF'\nfunction go { cat src/notes.md; }\nEOF")]
    [InlineData("cat > SCRATCH/r.sh <<'EOF'\ngo() { cat src/notes.md; }\nEOF")]
    public void Guard_ForAFunctionDefinedOnlyInsideAStoredQuotedHeredoc_StillNeverReadsItsBody(string template)
    {
        var verdict = Judge(template);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("S=\"SCRATCH\"; sed -i \"s/^A=.*/A=re.compile(r'(?m)(a\\\\|b)  +(?=\\\\S)')/\" \"$S/t.py\"; echo done")]
    [InlineData("S=\"SCRATCH\"; sed -i \"s/a/\\\\S/\" \"$S/t.py\"; echo done")]
    [InlineData("S=\"SCRATCH\"\nsed -i \"s/a/x\\\\S/\" \"$S/t.py\"")]
    public void Guard_ForAnAssignedVariableWhoseNameFollowsABackslashInsideAnArgument_StillResolvesItsLiteral(string template)
    {
        var verdict = Judge(template);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("S=\"SCRATCH\"\nread \\S\ncat \"$S/notes.md\"")]
    [InlineData("S=\"SCRATCH\"; declare \\S=src; cat \"$S/notes.md\"")]
    public void Guard_ForAVariableABackslashedWordRebinds_StillDeniesTheRead(string template) =>
        Assert.True(Judge(template).Denied, template);

    [Theory]
    [InlineData("LOG=SCRATCH/y.log\nwhile [ $n -lt 9 ]; do n=$((n+3)); done\ntail -3 \"$LOG\"")]
    [InlineData("n=0; LOG=SCRATCH/y.log\nwhile [ $n -lt 9 ]; do n=$((n+3)); done\ntail -3 \"$LOG\"")]
    [InlineData("L=SCRATCH\ntake() { local d=\"$L/$1.lock\"; cat \"$d/h\"; }")]
    [InlineData("export LOG=SCRATCH/y.log; tail -3 \"$LOG\"")]
    [InlineData("declare LOG=SCRATCH/y.log; tail -3 \"$LOG\"")]
    [InlineData("readonly LOG=SCRATCH/y.log; tail -3 \"$LOG\"")]
    public void Guard_ForAVariableAssignedOutsideTheTreeBesideACounterLoopOrADeclaration_AllowsTheRead(string template)
    {
        var verdict = Judge(template);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("LOG=SCRATCH/y.log\nwhile [ $n -lt 9 ]; do LOG=src/notes.md; n=$((n+3)); done\ntail -3 \"$LOG\"")]
    [InlineData("LOG=SCRATCH/y.log; LOG+=/../../x; tail -3 \"$LOG\"")]
    [InlineData("export L=src; cat \"$L/notes.md\"")]
    [InlineData("L=src\ntake() { local d=\"$L/$1.lock\"; cat \"$d/h\"; }")]
    [InlineData("take() { local d=\"$L/$1.lock\"; cat \"$d/h\"; }")]
    [InlineData("take() { local d=\"$1\"; cat \"$d\"; }")]
    public void Guard_ForADeclaredOrLoopedVariableThatMayLandInTheTree_StillDeniesTheRead(string template) =>
        Assert.True(Judge(template).Denied, template);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Guard_ForAnAssignmentHoldingHome_AnswersTheSameWhetherOrNotTheProcessHoldsHome(bool held)
    {
        var previous = Environment.GetEnvironmentVariable("HOME");
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        Environment.SetEnvironmentVariable("HOME", held ? profile : null);

        try
        {
            var verdict = Judge("L=\"$HOME/.terse-guard-probe/leases\"; tail -3 \"$L/a.log\"");

            Assert.False(verdict.Denied, verdict.Reason);
            Assert.True(Judge("L=\"$HOME/.terse-guard-probe\"; L=src; tail -3 \"$L/notes.md\"").Denied);
        }
        finally
        {
            Environment.SetEnvironmentVariable("HOME", previous);
        }
    }
}

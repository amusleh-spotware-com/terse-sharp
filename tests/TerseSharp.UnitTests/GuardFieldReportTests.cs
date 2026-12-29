using System.Globalization;
using System.Text.Json.Nodes;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class GuardFieldReportTests : IDisposable
{
    private readonly DirectoryInfo plain = Directory.CreateTempSubdirectory("terse-field-front-");
    private readonly DirectoryInfo dotnet = Directory.CreateTempSubdirectory("terse-field-backend-");

    private string Front => plain.FullName.Replace('\\', '/');

    private string Backend => dotnet.FullName.Replace('\\', '/');

    public void Dispose()
    {
        plain.Delete(recursive: true);
        dotnet.Delete(recursive: true);
    }

    [Theory]
    [InlineData("cd FRONT && ls src/features/bonds src/features/grid | head -40")]
    [InlineData("cd FRONT && echo x && cat src/components/grid/export.ts")]
    [InlineData("cd FRONT && npm run lint && sed -n 20,70p src/components/grid/DetailGrid.tsx")]
    [InlineData("cd FRONT && cat >> tests/e2e/bonds.spec.ts <<'EOF'\ntest('x', () => {});\nEOF")]
    [InlineData("cd FRONT && grep -n \"<section\\|role=\\\"region\\\"\\|className=\\\"flex\" src/components/grid/DetailGrid.tsx")]
    [InlineData("cd FRONT && echo a; cd FRONT && grep -nE \"vitest|playwright\" package.json")]
    public void Guard_ForATextReadAfterACdToATypeScriptRepository_AllowsIt(string command)
    {
        var verdict = Bash(command);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("grep -n \"<section\\|role=\\\"region\\\"\" notes.log", "search_regex query=\"<section|role=\\\"region\\\"\" glob=\"notes.log\"")]
    [InlineData("grep -nE \"a|b\" README.md", "search_regex query=\"a|b\" glob=\"README.md\"")]
    [InlineData("grep -rn TODO docs/", "search_text query=\"TODO\" glob=\"docs/\"")]
    [InlineData("grep -n \"Submit(\" src/App/OrderService.cs", "search_regex query=\"Submit\\(\" glob=\"src/App/OrderService.cs\"")]
    [InlineData("grep -nF \"Submit(\" README.md", "search_text query=\"Submit(\" glob=\"README.md\"")]
    [InlineData("grep -in todo README.md", "search_regex query=\"(?i)todo\" glob=\"README.md\"")]
    [InlineData("grep -n \"$pattern\" README.md", "search_text query=\"<the literal>\" glob=\"README.md\"")]
    [InlineData("grep -n x README.md CHANGELOG.md", "search_text query=\"x\" paths=[\"README.md\",\"CHANGELOG.md\"]")]
    [InlineData("ls src tests", "find_files globs=[\"src\",\"tests\"]")]
    [InlineData("ls 2>/dev/null", "find_files glob=\"*\"")]
    [InlineData("find src -name \"*.md\"", "find_files glob=\"src/**/*.md\"")]
    [InlineData("find . -name \"*.md\"", "find_files glob=\"**/*.md\"")]
    [InlineData("cat README.md CHANGELOG.md", "read_text paths=[\"README.md\",\"CHANGELOG.md\"]")]
    [InlineData("rg -g '*.md' foo docs/", "search_text query=\"foo\" glob=\"docs/**/*.md\"")]
    [InlineData("rg foo -g '*.md' docs/", "search_text query=\"foo\" glob=\"docs/**/*.md\"")]
    [InlineData("rg -t md foo docs/", "search_text query=\"foo\" glob=\"docs/\"")]
    [InlineData("grep -e foo -e bar README.md", "search_text queries=[\"foo\",\"bar\"] glob=\"README.md\"")]
    [InlineData("grep -E -e 'a|b' -e c README.md", "search_regex queries=[\"a|b\",\"c\"] glob=\"README.md\"")]
    [InlineData("grep -f pats.txt README.md", "search_text query=\"<the literal>\" glob=\"README.md\"")]
    [InlineData("grep --regexp=foo README.md", "search_text query=\"<the literal>\" glob=\"README.md\"")]
    [InlineData("grep -A 3 foo README.md", "search_text query=\"foo\" glob=\"README.md\"")]
    [InlineData("grep -n 5 README.md CHANGELOG.md", "search_text query=\"5\" paths=[\"README.md\",\"CHANGELOG.md\"]")]
    [InlineData("grep -w foo README.md", "search_regex query=\"\\b(?:foo)\\b\" glob=\"README.md\"")]
    [InlineData("rg --files -g '*.cs' src/", "find_files glob=\"src/**/*.cs\"")]
    [InlineData("grep -nie foo README.md", "search_regex query=\"(?i)foo\" glob=\"README.md\"")]
    [InlineData("grep -rL foo docs/", "search_text query=\"<the literal>\" glob=\"docs/\"")]
    [InlineData("tail -n +5 README.md", "read_text path=\"README.md\"")]
    [InlineData("head -n 5 README.md", "read_text path=\"README.md\"")]
    public void Routing_ForAShellTextRead_CarriesThePatternAsTheQueryAndOnlyPathsAsTheGlob(string command, string routing)
    {
        var verdict = Bash(command);

        Assert.True(verdict.Denied, command);
        Assert.Equal(routing, verdict.Routing);
    }

    [Fact]
    public void Routing_ForAPatternTooLongToRepeat_NamesNoPatternInsteadOfACutOne()
    {
        var verdict = Bash("grep -nE '" + string.Join('|', Enumerable.Repeat("alternative", 60)) + "' README.md");

        Assert.Equal("search_text query=\"<the literal>\" glob=\"README.md\"", verdict.Routing);
    }

    [Theory]
    [InlineData("sls -CaseS foo README.md", "search_text query=\"foo\" glob=\"README.md\"")]
    [InlineData("Get-ChildItem src -Recurse -Filter *.md", "find_files glob=\"src/**/*.md\"")]
    [InlineData("gci -r src/", "find_files glob=\"src/\"")]
    [InlineData("gci -af src/", "find_files glob=\"src/\"")]
    [InlineData("gci src/ -Recurse -Include *.md,*.txt", "find_files glob=\"src/\"")]
    [InlineData("sls -Pattern foo,bar -Path README.md", "search_regex queries=[\"(?i)foo\",\"(?i)bar\"] glob=\"README.md\"")]
    [InlineData("gc -Ra README.md", "read_text path=\"README.md\"")]
    [InlineData("gc README.md, CHANGELOG.md", "read_text paths=[\"README.md\",\"CHANGELOG.md\"]")]
    public void Routing_ForACmdletWithSwitchesAndLists_CarriesThePathsAndTheFilter(string command, string routing)
    {
        var verdict = PowerShell(command);

        Assert.True(verdict.Denied, command);
        Assert.Equal(routing, verdict.Routing);
    }

    [Theory]
    [InlineData("$d = 'FRONT/src/DetailGrids.tsx'; Write-Output x; Select-String $d -Pattern \"Button|DetailGridHandle|addType\\(\"")]
    [InlineData("$f = 'FRONT/sessions/x.jsonl'; Get-ChildItem (Split-Path $f) | Select-Object -First 3")]
    [InlineData("$root = 'FRONT'\n$f = \"$root/sessions/x.jsonl\"\nGet-Content $f -Tail 5")]
    [InlineData("$D = 'FRONT/a b/notes.md'; Get-Content $d")]
    public void PowerShell_ForAVariableAssignedALiteralOutsideTheTree_AllowsTheReadThatUsesIt(string command)
    {
        var verdict = PowerShell(command);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("$d = 'README.md'; Get-Content $d")]
    [InlineData("$d = 'FRONT/a.md'; $d = 'README.md'; Get-Content $d")]
    [InlineData("$d = 'FRONT/a.md'; foreach ($d in 'README.md') { Write-Output $d }; Get-Content $d")]
    [InlineData("if ($x) { Write-Output y; $d = 'FRONT/a.md' }; Get-Content $d")]
    [InlineData("$d = Join-Path $root 'a.md'; Get-Content $d")]
    [InlineData("$d = 'FRONT/a.md'; Get-Content '$d'")]
    [InlineData("$d = 'FRONT/a.md'; $global:d = 'README.md'; Get-Content $d")]
    [InlineData("$d = 'FRONT/a.md'; $script:d = 'src\\x.txt'; Get-Content $d")]
    [InlineData("$d = 'FRONT/a.md'; ${d} = 'README.md'; Get-Content $d")]
    [InlineData("$d = 'FRONT/a.md'; Set-Variable d README.md; Get-Content $d")]
    [InlineData("$d = 'FRONT/a.md'; set d README.md; Get-Content $d")]
    [InlineData("$d = 'FRONT/a.md'; Set-Item variable:d README.md; Get-Content $d")]
    [InlineData("$d = 'FRONT/a.md'; New-Variable -Name d -Value README.md -Force; Get-Content $d")]
    public void PowerShell_ForAVariableThatMayLandInTheTree_StillDeniesTheRead(string command) =>
        Assert.True(PowerShell(command).Denied, command);

    [Theory]
    [InlineData("sleep 1")]
    [InlineData("sleep 0.5 && curl -s localhost:5173")]
    [InlineData("kill 4242; sleep 2; npm run dev")]
    [InlineData("sleep 2s")]
    public void Bash_ForAPauseOfTwoSecondsOrLess_AllowsIt(string command) =>
        Assert.False(Bash(command).Denied, command);

    [Theory]
    [InlineData("sleep 3")]
    [InlineData("sleep 1; echo a; sleep 1; echo b; sleep 1")]
    [InlineData("sleep 1m")]
    [InlineData("sleep $N")]
    [InlineData("sleep infinity")]
    [InlineData("powershell -c \"Start-Sleep 1; Start-Sleep 60\"")]
    [InlineData("pwsh -Command \"Start-Sleep -Milliseconds 100; npm test; Start-Sleep -Seconds 300\"")]
    [InlineData("sleep 1; powershell -c \"Start-Sleep 60\"")]
    public void Bash_ForAPauseThatAddsUpToMoreThanTwoSecondsOrCannotBeRead_DeniesIt(string command) =>
        Assert.True(Bash(command).Denied, command);

    [Theory]
    [InlineData("Stop-Process -Id 4242; Start-Sleep -Milliseconds 500; Get-NetTCPConnection -LocalPort 5173")]
    [InlineData("Stop-Process -Id $ids -Force -Confirm:$false; Start-Sleep -Seconds 2; dotnet tool update -g tersesharp")]
    [InlineData("Start-Sleep 1")]
    [InlineData("Start-Sleep -s 2")]
    public void PowerShell_ForAPauseOfTwoSecondsOrLess_AllowsIt(string command) =>
        Assert.False(PowerShell(command).Denied, command);

    [Fact]
    public void PowerShell_ForALongPauseAfterStopProcess_NamesWaitProcessWithTheSameIds()
    {
        var verdict = PowerShell("Stop-Process -Id $ids -Force; Start-Sleep -Seconds 30; npm run dev");

        Assert.True(verdict.Denied);
        Assert.Equal("Wait-Process -Id $ids -Timeout 15", verdict.Routing);
        Assert.Contains("is not how you wait", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("kill -0", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Routing_ForACompoundInAnotherDotNetTree_CarriesItsRootAndKeepsThePipelineAndTheCdTogether()
    {
        await BackendProjectAsync();

        var body = string.Join('\n', Enumerable.Range(1, 19).Select(line => "print(" + line.ToString(CultureInfo.InvariantCulture) + ") # a line of the script"));
        var verdict = Bash("cd BACKEND && ls -la openapi docs docs/* | head -40 && git log --oneline -15 && python -I - openapi/v1.json <<'EOF'\n" + body + "\nEOF");

        Assert.True(verdict.Denied);
        Assert.Equal(
            "find_files root=\"" + Backend + "\" globs=[\"openapi\",\"docs\",\"docs/*\"] stamps=true  then  history root=\"" + Backend + "\" maxResults=15"
            + "  |  not replaced, keep each && and || condition on the replaced part and re-issue each in Bash as it stands: cd " + Backend + " && python -I - openapi/v1.json <<'EOF' ... (20 more lines, unchanged)",
            verdict.Routing);
    }

    [Theory]
    [InlineData("cd BACKEND && cat docs/plan.md", "read_text path=\"BACKEND/docs/plan.md\"")]
    [InlineData("cd BACKEND && cat src/App.cs", "get_file_outline path=\"BACKEND/src/App.cs\"")]
    [InlineData("cd BACKEND && grep -n x docs/plan.md", "search_text root=\"BACKEND\" query=\"x\" glob=\"docs/plan.md\"")]
    [InlineData("cd BACKEND && git diff", "diff_text root=\"BACKEND\"")]
    [InlineData("git -C BACKEND status", "changed_files root=\"BACKEND\"")]
    [InlineData("cd BACKEND && dotnet build", "load_workspace path=\"BACKEND\"  then  build project=\"BACKEND/Investments.csproj\"")]
    [InlineData("cd src && cat notes.md", "read_text path=\"src/notes.md\"")]
    [InlineData("cd src/TerseSharp.Core && grep -n x notes.md", "search_text query=\"x\" glob=\"src/TerseSharp.Core/notes.md\"")]
    [InlineData("cd src/TerseSharp.Core && cat > notes.txt", "write_text path=\"src/TerseSharp.Core/notes.txt\" content=\"<the text you were redirecting>\"")]
    public async Task Routing_AfterACdIntoADotNetTree_AddressesTheFileFromTheWorkspace(string command, string routing)
    {
        await BackendProjectAsync();

        var verdict = Bash(command);

        Assert.True(verdict.Denied, command);
        Assert.Equal(Placed(routing), verdict.Routing);
    }

    [Theory]
    [InlineData("grep -q marker README.md && rm -rf build")]
    [InlineData("cat README.md || rm -rf build")]
    [InlineData("git status --short | grep -q clean && git push")]
    [InlineData("git status --short | wc -l; npm test && cat README.md")]
    public void Guard_ForPartsJoinedByAnAndAnOrOrAPipe_NeverRunsOneWithoutTheOther(string command)
    {
        var verdict = Bash(command);

        Assert.True(verdict.Denied, command);
        Assert.Null(verdict.Rewrite);
        Assert.Contains("NO part of the command ran", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("grep -q marker README.md && rm -rf build", "rm -rf build")]
    [InlineData("git status --short | grep -q clean && git push", "git push")]
    public void Routing_ForALinkGatedOnAReplacedRead_SaysTheRemainderStillDependsOnIt(string command, string remainder)
    {
        var verdict = Bash(command);

        Assert.EndsWith("  then re-issue the allowed remainder in Bash, only if the replaced part before it held: " + remainder, verdict.Routing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("npm test | tail -5; git status --short || echo x", "as it stands: npm test | tail -5  |  echo x")]
    [InlineData("npm test | tail -5 && git status --short && gh auth status", ": npm test | tail -5 && gh auth status")]
    public void Routing_ForAPipelineNothingReplaces_ListsItWholeNotStageByStage(string command, string remainder)
    {
        var verdict = Bash(command);

        Assert.True(verdict.Denied, command);
        Assert.EndsWith(remainder, verdict.Routing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("| cat README.md")]
    [InlineData("| head -3; git status")]
    public void Guard_ForACommandOpeningWithAPipe_AnswersInsteadOfThrowing(string command) =>
        Assert.NotNull(Bash(command));

    [Fact]
    public void PowerShell_ForAMixedBatch_NamesTheSearchCallAndTheStatementsToRunUnchanged()
    {
        var verdict = PowerShell(
            "$s = \"FRONT\"; New-Item -ItemType Directory -Force \"$s\\dectest\" | Out-Null\n"
            + "& \"$s\\nswag-tool\\nswag.exe\" openapi2csclient /output:$s\\dectest\\Client.g.cs\n"
            + "Select-String -Path \"$s\\dectest\\Client.g.cs\" -Pattern ' FaceValue \\{| Interest \\{' | Select-Object -First 3");

        Assert.True(verdict.Denied);
        Assert.Null(verdict.Rewrite);
        Assert.Equal("search_regex query=\"(?i) FaceValue \\{| Interest \\{\" glob=\"" + Front + "/dectest/Client.g.cs\"", verdict.Routing);
        Assert.Contains("NOTHING in this PowerShell batch ran", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("statement 4", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("3 ('& \"$s\\nswag-tool\\nswag.exe\"", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("Bash", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("the matching terse-sharp tool", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Get-Content README.md")]
    [InlineData("git status")]
    public void PowerShell_ForASingleReplacedStatement_NeverCallsItBash(string command)
    {
        var verdict = PowerShell(command);

        Assert.True(verdict.Denied, command);
        Assert.DoesNotContain("Bash", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ForADenialNoCallCanBeNamedFor_NeverPrintsAnEmptyCall()
    {
        var context = JsonNode.Parse(ToolGuard.Render(Bash("cat \"$UNSET_BY_ANYTHING/a.md\"; npm test $(date)")))!["hookSpecificOutput"]!["additionalContext"]!.GetValue<string>();

        Assert.DoesNotContain("Call this instead:   ", context, StringComparison.Ordinal);
        Assert.Contains("npm test $(date)", context, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("printf \"a \\\"x ; git log --oneline -3 ; y\\\" b\" && echo hi")]
    [InlineData("echo \"a \\\" ; git log --oneline -3\" && echo hi")]
    public void Guard_ForAReplacedCommandNamedOnlyInsideAStringWithEscapedQuotes_RunsTheCommandAsTyped(string command)
    {
        var verdict = Bash(command);

        Assert.False(verdict.Denied, verdict.Reason);
        Assert.Null(verdict.Rewrite);
    }

    [Theory]
    [InlineData("echo \"a \\\" b\" ; git log --oneline -3")]
    [InlineData("echo \"it's \\\" fine\" && cat README.md && npm test")]
    public void Guard_ForAReplacedCommandAfterAStringWithEscapedQuotes_StillDeniesItWithoutARewrite(string command)
    {
        var verdict = Bash(command);

        Assert.True(verdict.Denied, command);
        Assert.Null(verdict.Rewrite);
        Assert.Contains("\\\"", verdict.Routing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("cat src/App/OrderService.cs")]
    [InlineData("cat README.md")]
    [InlineData("sleep 90")]
    public void Reason_ForAnyDenial_CarriesNoUsageStatistics(string command)
    {
        var reason = Bash(command).Reason;

        Assert.DoesNotContain("Bash calls", reason, StringComparison.Ordinal);
        Assert.DoesNotContain("one measured week", reason, StringComparison.Ordinal);
        Assert.InRange(reason.Length, 1, 560);
    }

    private Task BackendProjectAsync() =>
        File.WriteAllTextAsync(Path.Combine(dotnet.FullName, "Investments.csproj"), "<Project />", TestContext.Current.CancellationToken);

    private GuardVerdict Bash(string command) => Judge("Bash", command);

    private GuardVerdict PowerShell(string command) => Judge("PowerShell", command);

    private GuardVerdict Judge(string tool, string command) =>
        ToolGuard.Inspect(tool, new JsonObject { ["command"] = Placed(command) }, Fixtures.RepositoryRoot);

    private string Placed(string text) =>
        text.Replace("FRONT", Front, StringComparison.Ordinal).Replace("BACKEND", Backend, StringComparison.Ordinal);
}

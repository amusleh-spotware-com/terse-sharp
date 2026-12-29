using System.Globalization;
using System.Text.Json.Nodes;
using TerseSharp.Core;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class ToolGuardTests
{
    [Theory]
    [InlineData("Read", "file_path", "src/App/OrderService.cs")]
    [InlineData("Edit", "file_path", "src/App/Views/Shell.xaml")]
    [InlineData("Write", "file_path", "src/App/App.csproj")]
    [InlineData("Read", "file_path", "src/App/Views/Main.axaml")]
    [InlineData("Glob", "pattern", "**/*.cs")]
    public void Inspect_ForABuiltInOnDotNetSource_Denies(string tool, string key, string value) =>
        Assert.True(ToolGuard.Inspect(tool, new JsonObject { [key] = value }).Denied);

    [Theory]
    [InlineData("Read", "file_path", "README.md")]
    [InlineData("Write", "file_path", "notes/plan.txt")]
    [InlineData("Glob", "pattern", "**/*.json")]
    public void Inspect_ForABuiltInOnAnythingElse_Allows(string tool, string key, string value) =>
        Assert.False(ToolGuard.Inspect(tool, new JsonObject { [key] = value }).Denied);

    [Fact]
    public void Inspect_ForAGrepScopedToCSharp_Denies() =>
        Assert.True(ToolGuard.Inspect("Grep", new JsonObject { ["glob"] = "*.cs" }).Denied);

    [Fact]
    public void Inspect_ForAGrepWithNoDotNetScope_Allows() =>
        Assert.False(ToolGuard.Inspect("Grep", new JsonObject { ["pattern"] = "TODO" }).Denied);

    [Theory]
    [InlineData("grep -rn Submit src/App/OrderService.cs")]
    [InlineData("cat src/App/App.csproj")]
    [InlineData("rg Submit --glob *.cs")]
    [InlineData("dotnet build src/App/App.csproj")]
    [InlineData("find . -name \"*.cs\"")]
    [InlineData("fd --extension cs src/App/OrderService.cs")]
    [InlineData("ls src/App/*.cs")]
    [InlineData("dir src\\App\\App.csproj")]
    [InlineData("tree src/App/Views/Shell.xaml")]
    [InlineData("wc -l src/App/OrderService.cs")]
    [InlineData("nl src/App/OrderService.cs")]
    public void Inspect_ForAShellTextToolOnDotNetSource_Denies(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied);

    [Theory]
    [InlineData("dotnet pack src/App/App.csproj")]
    [InlineData("dotnet restore src/App/App.csproj")]
    [InlineData("git add src/App/OrderService.cs")]
    [InlineData("head -40")]
    [InlineData("wc -l")]
    public void Inspect_ForAShellCommandThatIsNotATextRead_Allows(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied);

    [Theory]
    [InlineData("dotnet format analyzers TerseSharp.slnx --verify-no-changes")]
    [InlineData("dotnet format style --severity info")]
    [InlineData("dotnet clean")]
    [InlineData("cd src && dotnet clean App.csproj")]
    [InlineData("dotnet watch test")]
    [InlineData("dotnet watch --project src/App build")]
    public void Inspect_ForADotnetCommandTerseSharpReplaces_Denies(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied);

    [Theory]
    [InlineData("dotnet restore")]
    [InlineData("dotnet pack src/App -c Release")]
    [InlineData("dotnet publish")]
    [InlineData("dotnet run --project src/App")]
    [InlineData("dotnet watch run")]
    [InlineData("dotnet watch run --launch-profile test")]
    [InlineData("dotnet watch run -- test")]
    [InlineData("dotnet build-server shutdown")]
    [InlineData("dotnet tool update -g TerseSharp")]
    public void Inspect_ForADotnetCommandNoToolReplaces_Allows(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied);

    [Fact]
    public void Inspect_ForDotnetFormat_NamesTheCleanupReplacement() =>
        Assert.Contains(
            "cleanup verify=true",
            ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "dotnet format --verify-no-changes" }).Reason,
            StringComparison.Ordinal);

    [Fact]
    public void Inspect_ForDotnetClean_NamesTheCleanTool() =>
        Assert.Contains(
            "use clean",
            ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "dotnet clean" }).Reason,
            StringComparison.Ordinal);

    [Theory]
    [InlineData("site/theme.css")]
    [InlineData("data/export.csv")]
    [InlineData("wwwroot/app.js")]
    [InlineData("scripts/build.csx")]
    [InlineData("notes-about-cs.md")]
    public void Inspect_ForAnExtensionThatMerelyStartsLikeCSharp_Allows(string path) =>
        Assert.False(ToolGuard.Inspect("Read", new JsonObject { ["file_path"] = path }).Denied);

    [Fact]
    public void Inspect_ForARazorFile_DeniesAndNamesTheRazorTools()
    {
        foreach (var path in new[] { "Components/Card.razor", "Pages/Index.cshtml", "Components/Card.razor.css", "Components/Card.razor.js" })
        {
            var verdict = ToolGuard.Inspect("Read", new JsonObject { ["file_path"] = path });

            Assert.True(verdict.Denied);
            Assert.Contains("razor_outline", verdict.Reason, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Inspect_ForAnEditOfARazorFile_NamesTheRazorEditTools()
    {
        var verdict = ToolGuard.Inspect("Edit", new JsonObject { ["file_path"] = "Components/Card.razor" });

        Assert.True(verdict.Denied);
        Assert.Contains("razor_set_attribute", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_ForAGrepTypedToRazor_Denies() =>
        Assert.True(ToolGuard.Inspect("Grep", new JsonObject { ["type"] = "cshtml" }).Denied);

    [Fact]
    public void Inspect_ForAGrepTypedToCSharp_Denies() =>
        Assert.True(ToolGuard.Inspect("Grep", new JsonObject { ["type"] = "cs" }).Denied);

    [Theory]
    [InlineData("cd src && cat Foo.cs")]
    [InlineData("ls | grep x Foo.cs")]
    [InlineData("echo hi; cat App.csproj")]
    public void Inspect_ForATextReadLaterInACompoundCommand_Denies(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied);

    [Fact]
    public async Task RunAsync_WhenToolNameIsNotAString_AllowsRatherThanCrashing()
    {
        var output = new StringWriter();

        await ToolGuard.RunAsync(
            new StringReader("{\"tool_name\":42,\"tool_input\":{}}"),
            output,
            TestContext.Current.CancellationToken);

        Assert.Equal("{}", output.ToString().Trim());
    }

    [Fact]
    public void Inspect_ForAToolTheGuardDoesNotCover_Allows() =>
        Assert.False(ToolGuard.Inspect("WebFetch", new JsonObject { ["url"] = "https://example.com/a.cs" }).Denied);

    [Fact]
    public void Render_ForADenial_NamesTheReplacementTools()
    {
        var text = ToolGuard.Render(ToolGuard.Inspect("Read", new JsonObject { ["file_path"] = "A.cs" }));

        Assert.Contains("\"permissionDecision\":\"deny\"", text, StringComparison.Ordinal);
        Assert.Contains("get_file_outline", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ForAnAllowedCall_IsAnEmptyObject() =>
        Assert.Equal("{}", ToolGuard.Render(ToolGuard.Inspect("Read", new JsonObject { ["file_path"] = "a.md" })));

    [Fact]
    public async Task RunAsync_ForMalformedInput_AllowsRatherThanCrashing()
    {
        var output = new StringWriter();

        await ToolGuard.RunAsync(new StringReader("not json"), output, TestContext.Current.CancellationToken);

        Assert.Equal("{}", output.ToString().Trim());
    }

    [Theory]
    [InlineData("Read", "file_path", "src/App/Strings.resx")]
    [InlineData("Edit", "file_path", "src/App/Strings.fr.resx")]
    [InlineData("Read", "file_path", "src/App/Views/Resources.resw")]
    public void Inspect_ForABuiltInOnAResourceFile_Denies(string tool, string key, string value) =>
        Assert.True(ToolGuard.Inspect(tool, new JsonObject { [key] = value }).Denied);

    [Fact]
    public void Render_ForAResourceDenial_NamesTheResxTools()
    {
        var verdict = ToolGuard.Inspect("Read", new JsonObject { ["file_path"] = "src/App/Strings.resx" });

        Assert.Contains("resx_get", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("get_file_outline", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ForAResourceEdit_NamesTheResxWriters()
    {
        var verdict = ToolGuard.Inspect("Edit", new JsonObject { ["file_path"] = "src/App/Strings.resx" });

        Assert.Contains("resx_set", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Write")]
    [InlineData("Edit")]
    public void Render_ForASourceFileThatDoesNotExist_NamesTheToolThatCanCreateIt(string tool)
    {
        var verdict = ToolGuard.Inspect(tool, new JsonObject { ["file_path"] = MissingSourcePath() });

        Assert.Contains("write_text(path, content, force=true)", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("replace_symbol_body", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ForASourceFileThatExists_NamesTheCompileGatedEditors()
    {
        var verdict = ToolGuard.Inspect("Edit", new JsonObject { ["file_path"] = Fixtures.OrderServicePath });

        Assert.Contains("replace_symbol_body", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("write_text(path, content, force=true)", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Write")]
    [InlineData("Edit")]
    public void Render_ForASourceWriteDenial_SaysExternalChangesArePickedUpAutomatically(string tool)
    {
        var verdict = ToolGuard.Inspect(tool, new JsonObject { ["file_path"] = "src/App/OrderService.cs" });

        Assert.Contains("picked up automatically", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Read", "file_path", "src/App/OrderService.cs")]
    [InlineData("Grep", "glob", "*.cs")]
    [InlineData("Read", "file_path", "src/App/Views/Shell.xaml")]
    public void Render_ForADenialThatWritesNothing_OmitsTheFreshnessClause(string tool, string key, string value)
    {
        var verdict = ToolGuard.Inspect(tool, new JsonObject { [key] = value });

        Assert.DoesNotContain("picked up automatically", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ForARelativeSourcePath_NeverRecommendsAnUnconditionalOverwrite()
    {
        var verdict = ToolGuard.Inspect("Edit", new JsonObject { ["file_path"] = "src/App/OrderService.cs" });

        Assert.Contains("replace_symbol_body", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("when the file does not exist yet", verdict.Reason, StringComparison.Ordinal);
    }

    private static string MissingSourcePath() =>
        Path.Combine(Fixtures.RepositoryRoot, "src", "terse-guard-" + Guid.NewGuid().ToString("N") + ".cs");

    [Fact]
    public void Inspect_ForAGlobOverXaml_NamesTheXamlToolsBeforeFindFiles()
    {
        var verdict = ToolGuard.Inspect("Glob", new JsonObject { ["pattern"] = "**/*.xaml" });

        Assert.True(verdict.Denied);
        Assert.Contains("xaml_find", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("xaml_styles", verdict.Reason, StringComparison.Ordinal);
        Assert.True(
            verdict.Reason.IndexOf("xaml_resolve", StringComparison.Ordinal)
                < verdict.Reason.IndexOf("find_files", StringComparison.Ordinal),
            verdict.Reason);
    }

    [Fact]
    public void Inspect_ForAShellWalkOverXaml_NamesTheXamlTools()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "ls src/App/Views/*.xaml" });

        Assert.True(verdict.Denied);
        Assert.Contains("xaml_find", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Glob", "pattern", "**/*.resx")]
    [InlineData("Grep", "glob", "*.resw")]
    public void Inspect_ForAGlobOrGrepOverResources_NamesTheResxQueryTools(string tool, string key, string value)
    {
        var verdict = ToolGuard.Inspect(tool, new JsonObject { [key] = value });

        Assert.True(verdict.Denied);
        Assert.Contains("resx_find", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("resx_validate", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Get-ChildItem -Recurse -Filter *.cs")]
    [InlineData("gci src/App/Views/*.xaml")]
    [InlineData("Select-String Submit src/App/OrderService.cs")]
    [InlineData("sls TODO src/App/App.csproj")]
    [InlineData("Get-Content src/App/OrderService.cs")]
    [InlineData("gc src/App/Strings.resx")]
    public void Inspect_ForAPowerShellTextReadOnDotNetSource_Denies(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied);
    [Fact]
    public void Inspect_ForAGrepTypedToXaml_NamesTheXamlToolsRatherThanTheCSharpOnes()
    {
        var verdict = ToolGuard.Inspect("Grep", new JsonObject { ["type"] = "xaml" });

        Assert.True(verdict.Denied);
        Assert.Contains("xaml_find", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("find_usages", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("search_symbols", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git status")]
    [InlineData("git status --porcelain")]
    [InlineData("git status --short")]
    [InlineData("git diff")]
    [InlineData("git diff --cached")]
    [InlineData("git diff main...HEAD --stat")]
    [InlineData("git -C src/App status")]
    [InlineData("git -c core.pager=cat status")]
    [InlineData("git --no-pager diff")]
    [InlineData("git.exe status")]
    [InlineData("cd src && git diff")]
    [InlineData("git log --oneline -20")]
    [InlineData("git -c core.pager=cat log")]
    [InlineData("git show --stat HEAD")]
    [InlineData("git show HEAD:src/App/OrderService.cs")]
    public void Inspect_ForAGitCommandTerseSharpReplaces_Denies(string command) =>
            Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied);

    [Theory]
    [InlineData("git log --oneline -20", "history maxResults=20")]
    [InlineData("git log -S RepeatSteer", "history contains=RepeatSteer")]
    [InlineData("git show --stat HEAD", "history")]
    [InlineData("git show HEAD:src/App/OrderService.cs", "read_text")]
    [InlineData("git log -3 -- src/App/OrderService.cs", "history maxResults=3 path=src/App/OrderService.cs")]
    [InlineData("git log --max-count=5 --grep=release", "history maxResults=5 message=release")]
    [InlineData("git log -SRepeatSteer", "history contains=RepeatSteer")]
    [InlineData("git show 1a2b3c4d", "history commit=1a2b3c4d")]
    [InlineData("git diff main...HEAD", "diff_symbols baseRef=main...HEAD")]
    [InlineData("git diff -- src/App/OrderService.cs", "diff_symbols path=src/App/OrderService.cs")]
    [InlineData("git diff -- src/App/App.csproj", "diff_text path=src/App/App.csproj")]
    [InlineData("git diff README.md", "diff_text path=README.md")]
    [InlineData("git diff --cached -- src/App/App.csproj", "diff_text staged=true path=src/App/App.csproj")]
    [InlineData("git diff -- Directory.Build.targets", "diff_text path=Directory.Build.targets")]
    [InlineData("git diff -- .editorconfig", "diff_text path=.editorconfig")]
    [InlineData("git diff -- src/TerseSharp.Core", "diff_symbols path=src/TerseSharp.Core")]
    [InlineData("git diff src/TerseSharp.Core", "diff_symbols path=src/TerseSharp.Core")]
    [InlineData("git diff -- fixtures/FixtureSolution/src/Fixture.Trading", "diff_symbols path=fixtures/FixtureSolution/src/Fixture.Trading")]
    [InlineData("git diff -- src/App/Program.CS", "diff_symbols path=src/App/Program.CS")]
    [InlineData("git status", "changed_files")]
    public void Inspect_ForGitHistoryInADotNetTree_NamesTheToolThatReplacesIt(string command, string replacement)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.Equal(replacement, verdict.Routing);
    }

    [Theory]
    [InlineData("git blame src/App/OrderService.cs")]
    [InlineData("git difftool")]
    [InlineData("git stash show -p")]
    [InlineData("git commit -m \"diff status\"")]
    [InlineData("git push origin main")]
    [InlineData("git stash")]
    [InlineData("git tag -s v0.40.0 -m \"signed\"")]
    public void Inspect_ForAGitCommandNoToolReplaces_Allows(string command) =>
            Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied);

    [Fact]
    public void Inspect_ForGitStatus_NamesChangedFiles() =>
        Assert.Contains(
            "changed_files",
            ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git status --porcelain" }).Reason,
            StringComparison.Ordinal);

    [Fact]
    public void Inspect_ForGitDiff_NamesDiffSymbolsBeforeDiffText() =>
        Assert.Contains(
            "diff_symbols, then diff_text",
            ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git diff main" }).Reason,
            StringComparison.Ordinal);

    [Theory]
    [InlineData("git status")]
    [InlineData("git diff")]
    [InlineData("dotnet build")]
    [InlineData("dotnet test")]
    public void Inspect_ForAReplacedCommand_TellsTheAgentNotToRunItInBashAgain(string command) =>
        Assert.Contains(
            "do not run this in Bash again",
            ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Reason,
            StringComparison.Ordinal);

    [Theory]
    [InlineData("git status --porcelain")]
    [InlineData("git diff main")]
    public async Task Inspect_ForAGitCommandOutsideADotNetTree_Allows(string command)
    {
        var directory = Directory.CreateTempSubdirectory("terse-guard-plain");

        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "index.ts"), "export {};", TestContext.Current.CancellationToken);

            var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, directory.FullName);

            Assert.False(verdict.Denied, NotHermetic(directory.FullName, verdict.Reason));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    private static string NotHermetic(string directory, string fallback) => ToolGuard.Marker(directory) is { Length: > 0 } marker
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"this sandbox is meant to sit outside every .NET tree, and the guard found a solution marker at '{marker}' at or above '{directory}' - delete that stray file, it is not this test's")
            : fallback;

    [Fact]
    public async Task Inspect_ForAGitCommandUnderADotNetProject_Denies()
    {
        var directory = Directory.CreateTempSubdirectory("terse-guard-solution");
        var nested = directory.CreateSubdirectory("src").CreateSubdirectory("App");

        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "App.csproj"), "<Project />", TestContext.Current.CancellationToken);

            Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git status" }, nested.FullName).Denied);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Theory]
    [InlineData("\"git\" diff")]
    [InlineData("'git' status")]
    [InlineData("GIT_PAGER=cat git diff")]
    [InlineData("GIT_PAGER=cat GIT_CONFIG_NOSYSTEM=1 git status")]
    [InlineData("(git status)")]
    [InlineData("( git diff )")]
    [InlineData("\"dotnet\" build")]
    [InlineData("DOTNET_CLI_TELEMETRY_OPTOUT=1 dotnet test")]
    [InlineData("(dotnet build)")]
    [InlineData("\"grep\" -r Order src/App/OrderService.cs")]
    [InlineData("LC_ALL=C grep -r Order src/App/OrderService.cs")]
    public void Inspect_ForAReplacedCommandBehindAQuoteEnvPrefixOrSubShell_StillDenies(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Theory]
    [InlineData("GIT_PAGER=cat git blame src/App/OrderService.cs")]
    [InlineData("\"git\" commit -m \"diff status\"")]
    [InlineData("(git push origin main)")]
    [InlineData("DOTNET_CLI_TELEMETRY_OPTOUT=1 dotnet restore")]
    [InlineData("\"dotnet\" pack src/App")]
    public void Inspect_ForAnUnreplacedCommandBehindAQuoteEnvPrefixOrSubShell_StillAllows(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Fact]
    public async Task LockHolders_ForThisProcess_NamesItAsTheServerRatherThanAnUnknownPid()
    {
        var pid = Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var described = await LockHolders.DescribeAsync("MSB3027: Could not copy \"terse.dll\". The file is locked by: \"terse (" + pid + ")\"", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("holder pid=" + pid, described, StringComparison.Ordinal);
        Assert.Contains("this terse server", described, StringComparison.Ordinal);
        Assert.Contains("startedUtc=", described, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LockHolders_ForAPidThatIsGone_SaysTheLockIsReleasedInsteadOfGuessing()
    {
        var described = await LockHolders.DescribeAsync("The file is locked by: \"testhost (2147483646)\"", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("holder pid=2147483646", described, StringComparison.Ordinal);
        Assert.Contains("already gone", described, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LockHolders_WithNoPidInTheOutput_AddsNothing() =>
        Assert.Equal(string.Empty, await LockHolders.DescribeAsync("MSB3021: Unable to copy file, access is denied.", cancellationToken: TestContext.Current.CancellationToken));

    [Theory]
    [InlineData("src/Fixture.Trading/OrderService.cs(12,5): warning CA1822: mark as static")]
    [InlineData("Microsoft.Build.Tasks.Core (17.0) could not be resolved")]
    [InlineData("Restore (1) succeeded in 2.3s")]
    public async Task LockHolders_ForTextThatMerelyLooksLikeAPid_AddsNothing(string output) =>
            Assert.Equal(string.Empty, await LockHolders.DescribeAsync(output, cancellationToken: TestContext.Current.CancellationToken));

    [Theory]
    [InlineData("$(git status)")]
    [InlineData("X=$(git status --porcelain)")]
    [InlineData("FILES=$(git diff --name-only)")]
    [InlineData("$(dotnet build)")]
    [InlineData("`git diff`")]
    [InlineData("$(git log --oneline -1)")]
    public void Inspect_ForAReplacedCommandInsideACommandSubstitution_StillDenies(string command) =>
            Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Theory]
    [InlineData("$(git rev-parse --abbrev-ref HEAD)")]
    [InlineData("$(git log -1 --format=%H)")]
    [InlineData("SHA=$(git rev-parse HEAD)")]
    [InlineData("$(dotnet restore)")]
    public void Inspect_ForAnUnreplacedCommandInsideACommandSubstitution_StillAllows(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Fact]
    public async Task StillLocked_WhenTheBuildNamedNoHolder_DoesNotPromiseAListBelow()
    {
        var note = await Server.Tools.BuildTools.StillLockedAsync("build", "MSB3021: Unable to copy file, access is denied.", cancellationToken: TestContext.Current.CancellationToken);

        Assert.DoesNotContain("below before stopping it", note, StringComparison.Ordinal);
        Assert.Contains("named no holding process", note, StringComparison.Ordinal);
        Assert.DoesNotContain("holder pid=", note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StillLocked_WhenTheBuildNamedAHolder_PointsAtTheListItAppends()
    {
        var pid = Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var note = await Server.Tools.BuildTools.StillLockedAsync("run_tests", "The file is locked by: \"terse (" + pid + ")\"", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("Resolve each holder below before stopping it.", note, StringComparison.Ordinal);
        Assert.Contains("holder pid=" + pid, note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git ls-files")]
    [InlineData("git -C src ls-files")]
    [InlineData("git ls-files fixtures")]
    public void Inspect_ForABareGitLsFiles_NamesFindFilesTracked(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.Contains("find_files tracked=true", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git ls-files --others --exclude-standard")]
    [InlineData("git ls-files --deleted")]
    [InlineData("git ls-files -z")]
    [InlineData("git ls-remote")]
    public void Inspect_ForAGitListingNothingReplaces_Allows(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Fact]
    public async Task Inspect_ForAGitCommandDirectedAtADirectoryWithNoSolution_Allows()
    {
        var (dotnet, plain) = await TreesAsync();

        var directed = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git -C " + plain + " ls-files" }, dotnet);
        var relative = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git -C ../notes status" }, dotnet);
        var operand = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git status ../notes" }, dotnet);

        Assert.False(directed.Denied, NotHermetic(plain, directed.Reason));
        Assert.False(relative.Denied, NotHermetic(plain, relative.Reason));
        Assert.False(operand.Denied, NotHermetic(plain, operand.Reason));
    }

    [Fact]
    public async Task Inspect_ForAGitCommandDirectedAtTheDotNetTreeItself_StillDenies()
    {
        var (dotnet, _) = await TreesAsync();

        var here = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git status" }, dotnet);
        var inside = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git -C . diff" }, dotnet);

        Assert.True(here.Denied, here.Reason);
        Assert.True(inside.Denied, inside.Reason);
    }

    private static async Task<(string DotNet, string Plain)> TreesAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "terse-guard-" + Guid.NewGuid().ToString("N"));
        var dotnet = Path.Combine(root, "solution");
        var plain = Path.Combine(root, "notes");

        Directory.CreateDirectory(dotnet);
        Directory.CreateDirectory(plain);

        await File.WriteAllTextAsync(Path.Combine(dotnet, "App.csproj"), "<Project />", TestContext.Current.CancellationToken);

        return (dotnet, plain);
    }

    [Theory]
    [InlineData("dotnet format analyzers TerseSharp.slnx --verify-no-changes --severity info", "cleanup verify=true fix=analyzers")]
    [InlineData("dotnet format style TerseSharp.slnx --verify-no-changes --severity info", "cleanup verify=true fix=style")]
    [InlineData("dotnet format analyzers", "cleanup fix=analyzers")]
    [InlineData("dotnet format style", "cleanup fix=style")]
    public void Inspect_ForDotnetFormatWithASubcommand_NamesTheExactCleanupThatVerifiesTheSameThing(string command, string replacement)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.Contains(replacement, verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_ForDotnetFormatWithoutASubcommand_StillNamesTheWhitespaceAndCleanupPair()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "dotnet format TerseSharp.slnx --verify-no-changes" });

        Assert.True(verdict.Denied);
        Assert.Contains("format verify=true", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("cleanup verify=true", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ForADenial_CarriesTheCompleteReplacementCallAsAdditionalContext()
    {
        var text = ToolGuard.Render(ToolGuard.Inspect("Read", new JsonObject { ["file_path"] = "src/OrderService.cs" }));

        Assert.Contains("\"additionalContext\":", text, StringComparison.Ordinal);
        Assert.Contains("Call this instead: get_file_outline path=\\u0022src/OrderService.cs\\u0022", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ForAnAllowedCall_CarriesNoAdditionalContext()
    {
        var text = ToolGuard.Render(ToolGuard.Inspect("Read", new JsonObject { ["file_path"] = "notes.txt" }));

        Assert.DoesNotContain("additionalContext", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("dotnet build", "build")]
    [InlineData("dotnet test", "run_tests")]
    [InlineData("git status", "changed_files")]
    [InlineData("git diff", "diff_symbols")]
    public void Render_ForAReplacedShellCommand_RoutesToTheToolThatAnswersIt(string command, string expected)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied, command);
        Assert.Equal(expected, verdict.Routing);
    }

    [Fact]
    public void Render_ForAXamlRead_RoutesToTheXamlOutlineRatherThanTheCSharpOne()
    {
        var verdict = ToolGuard.Inspect("Read", new JsonObject { ["file_path"] = "Views/Main.xaml" });

        Assert.Equal("xaml_outline path=\"Views/Main.xaml\"", verdict.Routing);
    }

    [Fact]
    public void Entry_ForADeniedCall_RecordsTheVerdictRoutingSessionAndTranscript()
    {
        const string Payload = """
            {
              "tool_name": "Bash",
              "cwd": "C:/repo",
              "session_id": "s-1",
              "transcript_path": "C:/t/s-1.jsonl",
              "tool_input": { "command": "dotnet build" }
            }
            """;

        var line = ToolGuard.Entry(Payload, ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "dotnet build" }, Fixtures.RepositoryRoot));

        Assert.Contains("\"tool\":\"Bash\"", line, StringComparison.Ordinal);
        Assert.Contains("\"denied\":true", line, StringComparison.Ordinal);
        Assert.Contains("\"routing\":\"build\"", line, StringComparison.Ordinal);
        Assert.Contains("\"session\":\"s-1\"", line, StringComparison.Ordinal);
        Assert.Contains("\"transcript\":\"C:/t/s-1.jsonl\"", line, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", line, StringComparison.Ordinal);
    }

    [Fact]
    public void Entry_ForMalformedPayload_StillProducesOneLineRatherThanThrowing()
    {
        var line = ToolGuard.Entry("not json at all", new GuardVerdict(false, string.Empty));

        Assert.Contains("\"denied\":false", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_WithTheDecisionLogOn_AppendsOneJsonLinePerDecision()
    {
        var path = Path.Combine(Path.GetTempPath(), "terse-guard-log-" + Guid.NewGuid().ToString("N") + ".jsonl");

        Environment.SetEnvironmentVariable("TERSE_GUARD_LOG", path);

        try
        {
            await ToolGuard.RunAsync(
                new StringReader("""{"tool_name":"Bash","tool_input":{"command":"dotnet build"}}"""),
                new StringWriter(),
                TestContext.Current.CancellationToken);

            var lines = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);

            Assert.Single(lines);
            Assert.Contains("\"tool\":\"Bash\"", lines[0], StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TERSE_GUARD_LOG", null);
            File.Delete(path);
        }
    }

    [Fact]
    public async Task RunAsync_WithNoDecisionLogConfigured_WritesNothing()
    {
        var output = new StringWriter();

        Environment.SetEnvironmentVariable("TERSE_GUARD_LOG", null);

        await ToolGuard.RunAsync(
            new StringReader("""{"tool_name":"Read","tool_input":{"file_path":"notes.txt"}}"""),
            output,
            TestContext.Current.CancellationToken);

        Assert.Equal("{}", output.ToString().Trim());
    }

    [Theory]
    [InlineData("cat src/App/OrderService.cs", "get_file_outline path=\"src/App/OrderService.cs\"")]
    [InlineData("cat src/App/Strings.resx", "resx_get path=\"src/App/Strings.resx\"")]
    [InlineData("head -n 5 Views/Main.xaml", "xaml_outline path=\"Views/Main.xaml\"")]
    public void Routing_ForABashTextRead_NamesTheReaderForThatFileKind_NotASearchForTheCommandText(string command, string expected)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.Equal(expected, verdict.Routing);
    }

    [Fact]
    public void Routing_ForAGrepTypedToXaml_NamesXamlFindRatherThanSearchSymbols()
    {
        var verdict = ToolGuard.Inspect("Grep", new JsonObject { ["type"] = "xaml", ["pattern"] = "Binding Path" });

        Assert.Equal("xaml_find query=\"Binding Path\"", verdict.Routing);
    }

    [Fact]
    public void Routing_ForAGrepOverCSharp_NamesSearchTextWhichAcceptsAnyPattern()
    {
        var verdict = ToolGuard.Inspect("Grep", new JsonObject { ["glob"] = "*.cs", ["pattern"] = "log.*Error" });

        Assert.Equal("search_text query=\"log.*Error\"", verdict.Routing);
    }

    [Fact]
    public void Routing_ForAnEditOfCSharp_NamesTheOutlineThenTheSymbolEditor_NotAPathOnlyCall()
    {
        var verdict = ToolGuard.Inspect("Edit", new JsonObject { ["file_path"] = "src/App/OrderService.cs" });

        Assert.Equal(
            "get_file_outline path=\"src/App/OrderService.cs\", then replace_symbol_body symbolId=<a member it lists>",
            verdict.Routing);
    }

    [Fact]
    public void Routing_NeverContradictsTheReasonItShipsWith()
    {
        var verdict = ToolGuard.Inspect("Grep", new JsonObject { ["type"] = "xaml", ["pattern"] = "Foo" });

        Assert.DoesNotContain("search_symbols", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("search_symbols", verdict.Routing!, StringComparison.Ordinal);
    }

    [Fact]
    public void Coverage_InADotNetTree_ReportsEveryMeasuredBreachClassDenied()
    {
        var coverage = ToolGuard.Coverage(Fixtures.RepositoryRoot);

        Assert.True(coverage.Complete, coverage.Detail);
        Assert.Equal(
            "read-cs=denied bash-text=denied dotnet-build=denied dotnet-test=denied git-status=denied git-diff=denied",
            coverage.Detail);
    }

    [Fact]
    public void Coverage_OutsideADotNetTree_ReportsTheGitRowsAsAllowedBecauseNothingReplacesThem()
    {
        var coverage = ToolGuard.Coverage(Path.GetTempPath());

        Assert.False(coverage.Complete, NotHermetic(Path.GetTempPath(), coverage.Detail));
        Assert.Contains("git-status=allowed", coverage.Detail, StringComparison.Ordinal);
        Assert.Contains("git-diff=allowed", coverage.Detail, StringComparison.Ordinal);
        Assert.Contains("read-cs=denied", coverage.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git log -1 --format=%H")]
    [InlineData("git log --pretty=format:%s -5")]
    [InlineData("git show -s --format=%H HEAD")]
    [InlineData("git log --name-only -1")]
    [InlineData("git log -p")]
    [InlineData("GIT_PAGER=cat git log -p")]
    [InlineData("git log --stat -3")]
    [InlineData("git log --follow src/App/OrderService.cs")]
    [InlineData("git log --graph --oneline")]
    [InlineData("git log --author=amusleh")]
    public void Inspect_ForAGitShapeHistoryCannotProduce_AllowsItBecauseNothingReplacesIt(string command) =>
            Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Fact]
    public async Task LockHolders_ForThisProcess_NamesTheExecutableItRunsSoTheCommandLineNeedsNoShellOut()
    {
        var pid = Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var output = "MSB3027: Could not copy \"terse.dll\". The file is locked by: \"testhost (" + pid + ")\"";
        var executable = Environment.ProcessPath!;
        var described = await LockHolders.DescribeAsync(output, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("exe=" + executable, described, StringComparison.Ordinal);
        Assert.Contains(
            "exe=" + Path.GetFileName(executable),
            await LockHolders.DescribeAsync(output, Path.GetDirectoryName(executable)!, TestContext.Current.CancellationToken),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git tag --list")]
    [InlineData("git tag -l \"v*\"")]
    [InlineData("git tag")]
    [InlineData("git tag --sort=-v:refname")]
    public void Guard_ForAGitTagListing_DeniesItAndNamesHistoryTags(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.Contains("history tags=true", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git tag v0.40.0")]
    [InlineData("git tag -a v0.40.0 -m \"release\"")]
    [InlineData("git tag -d v0.40.0")]
    [InlineData("git push origin v0.40.0")]
    public void Guard_ForAGitTagMutation_LeavesItAlone(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Theory]
    [InlineData("git diff --cached")]
    public void Guard_ForAStagedDiff_NamesTheStagedFormOfEveryToolThatAnswersIt(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.Contains("diff_symbols staged=true", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("diff_text staged=true", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("changed_files staged=true", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git diff --stat", "changed_files")]
    [InlineData("git diff --numstat", "changed_files")]
    [InlineData("git diff --name-only", "changed_files")]
    [InlineData("git diff --name-status", "changed_files")]
    [InlineData("git diff --cached --name-only", "changed_files staged=true")]
    [InlineData("git diff --staged --stat", "changed_files staged=true")]
    public void Guard_ForACountsOnlyDiff_RoutesToTheToolThatAdvertisesIt(string command, string routing)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.StartsWith(routing, verdict.Routing ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain("diff_symbols", verdict.Routing ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("dotnet test --list-tests", "list_tests")]
    [InlineData("dotnet list package", "package_list")]
    public void Guard_ForAListingCommand_RoutesToTheListingToolRatherThanTheRunner(string command, string routing)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.StartsWith(routing, verdict.Routing ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_ForAnUnstagedDiff_StillNamesDiffSymbolsRatherThanTheStagedForm()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git diff --stat" });

        Assert.True(verdict.Denied);
        Assert.Contains("diff_symbols", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("staged=true", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("powershell -NoProfile -Command \"Get-Process | Where-Object { $_.Name -match 'msbuild|dotnet' }\"")]
    [InlineData("echo 'dotnet build is what CI runs'")]
    [InlineData("gh pr create --body \"ran dotnet test; all green\"")]
    public void Guard_ForADriverNameInsideAQuotedArgument_DoesNotTreatItAsTheCommand(string command) =>
        Assert.False(
            ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied,
            command);

    [Fact]
    public void Guard_ForACompoundCommandWhoseLastSegmentIsReplaced_SaysNoPartOfItRan()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "git add src || git show --stat HEAD" },
            Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Null(verdict.Rewrite);
        Assert.Contains("git show --stat HEAD", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("NO part of the command ran", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_ForASingleReplacedCommand_DoesNotClaimItWasPartOfACompound()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git status --porcelain" });

        Assert.True(verdict.Denied);
        Assert.DoesNotContain("NO part of the command ran", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_WithEveryReplacementDisabledByTheProject_AllowsTheBuiltIn()
    {
        var overrides = ToolSettings.Parse("""{"tools":{"groups":{"xaml":false,"file":false}}}""", ToolSettings.FileName);

        Assert.False(ToolGuard.Inspect("Read", new JsonObject { ["file_path"] = "src/App/Views/Shell.xaml" }, null, overrides).Denied);
    }

    [Fact]
    public void Inspect_WithOnlyTheMarkupFamilyDisabled_StillDeniesBecauseAnotherToolStillServesIt()
    {
        var overrides = ToolSettings.Parse("""{"tools":{"groups":{"xaml":false}}}""", ToolSettings.FileName);

        Assert.True(ToolGuard.Inspect("Read", new JsonObject { ["file_path"] = "src/App/Views/Shell.xaml" }, null, overrides).Denied);
    }

    [Fact]
    public void Inspect_WithTheBuildFamilyDisabledByTheProject_AllowsDotnetBuildAndStillDeniesGitStatus()
    {
        var overrides = ToolSettings.Parse("""{"tools":{"groups":{"build":false}}}""", ToolSettings.FileName);

        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "dotnet build" }, null, overrides).Denied);
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git status" }, Fixtures.RepositoryRoot, overrides).Denied);
    }

    [Fact]
    public void Inspect_WithASettingsFileThatHidesNothing_DeniesExactlyAsBefore()
    {
        var overrides = ToolSettings.Parse("""{"tools":{"names":{"find_registrations":true}}}""", ToolSettings.FileName);

        Assert.True(ToolGuard.Inspect("Read", new JsonObject { ["file_path"] = "src/App/OrderService.cs" }, null, overrides).Denied);
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "dotnet build" }, null, overrides).Denied);
    }

    [Fact]
    public void Inspect_WithTheBuildFamilyDisabledByTheProject_AllowsDotnetCleanToo()
    {
        var overrides = ToolSettings.Parse("""{"tools":{"groups":{"build":false}}}""", ToolSettings.FileName);

        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "dotnet clean" }, null, overrides).Denied);
    }

    [Fact]
    public void Inspect_WithTheAnalysisFamilyDisabledByTheProject_AllowsDotnetFormat()
    {
        var overrides = ToolSettings.Parse("""{"tools":{"groups":{"analysis":false}}}""", ToolSettings.FileName);

        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "dotnet format" }, null, overrides).Denied);
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "dotnet build" }, null, overrides).Denied);
    }

    [Fact]
    public void Inspect_WithADirectorySharingAToolName_ReachesTheSameVerdictAsAnyOtherPath()
    {
        var overrides = ToolSettings.Parse("""{"tools":{"groups":{"xaml":false,"file":false}}}""", ToolSettings.FileName);

        Assert.False(ToolGuard.Inspect("Read", new JsonObject { ["file_path"] = "src/build/Views/Shell.xaml" }, null, overrides).Denied);
        Assert.False(ToolGuard.Inspect("Read", new JsonObject { ["file_path"] = "src/App/Views/Shell.xaml" }, null, overrides).Denied);
    }

    [Fact]
    public void Inspect_WithTheSearchFamilyDisabledByTheProject_AllowsAGrepScopedToCSharp()
    {
        var overrides = ToolSettings.Parse("""{"tools":{"groups":{"navigation":false,"file":false,"xaml":false}}}""", ToolSettings.FileName);

        Assert.False(ToolGuard.Inspect("Grep", new JsonObject { ["glob"] = "*.cs" }, null, overrides).Denied);
        Assert.True(ToolGuard.Inspect("Grep", new JsonObject { ["glob"] = "*.cs" }, null, ToolSettings.Parse("""{"tools":{"groups":{"navigation":false}}}""", ToolSettings.FileName)).Denied);
    }

    [Fact]
    public void Inspect_WithOnlyTheReadingToolsDisabled_AllowsCatAndStillDeniesGrepAndLs()
    {
        var overrides = ToolSettings.Parse("""{"tools":{"names":{"get_file_outline":false,"get_symbol_source":false,"xaml_outline":false,"read_text":false}}}""", ToolSettings.FileName);

        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "cat src/App/OrderService.cs" }, null, overrides).Denied);
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "grep -rn Submit src/App/OrderService.cs" }, null, overrides).Denied);
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "ls src/App/OrderService.cs" }, null, overrides).Denied);
    }

    [Fact]
    public void Inspect_WithOnlyTheSearchingToolsDisabled_AllowsAShellGrepAndStillDeniesCat()
    {
        var overrides = ToolSettings.Parse("""{"tools":{"names":{"search_symbols":false,"find_usages":false,"find_implementations":false,"search_text":false,"xaml_find":false}}}""", ToolSettings.FileName);

        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "grep -rn Submit src/App/OrderService.cs" }, null, overrides).Denied);
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "cat src/App/OrderService.cs" }, null, overrides).Denied);
    }

    [Fact]
    public void Inspect_WithTheSearchingToolsDisabled_StillDeniesAnInPlaceSedBecauseTheEditToolsServeIt()
    {
        var searching = ToolSettings.Parse("""{"tools":{"groups":{"navigation":false,"file":false,"xaml":false}}}""", ToolSettings.FileName);
        var editing = ToolSettings.Parse("""{"tools":{"groups":{"edit":false,"file":false,"refactor":false,"xaml":false}}}""", ToolSettings.FileName);

        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "sed -i s/a/b/ src/App/OrderService.cs" }, null, searching).Denied);
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "sed -i s/a/b/ src/App/OrderService.cs" }, null, editing).Denied);
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "awk {print} src/App/OrderService.cs" }, null, searching).Denied);
    }

    [Fact]
    public void Entry_ForACallTheProjectStoodDown_RecordsItAsAStandDownWithItsReason()
    {
        const string Payload = """{"tool_name":"Bash","tool_input":{"command":"dotnet build"},"cwd":"C:/repo"}""";

        var overrides = ToolSettings.Parse("""{"tools":{"groups":{"build":false}}}""", ToolSettings.FileName);
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "dotnet build" }, null, overrides);

        Assert.False(verdict.Denied);
        Assert.Contains("\"standDown\":true", ToolGuard.Entry(Payload, verdict), StringComparison.Ordinal);
        Assert.Contains("use build", ToolGuard.Entry(Payload, verdict), StringComparison.Ordinal);
    }

    [Fact]
    public void Entry_ForACallNothingReplaces_RecordsNoStandDown()
    {
        const string Payload = """{"tool_name":"Bash","tool_input":{"command":"npm install"}}""";

        var line = ToolGuard.Entry(Payload, ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "npm install" }));

        Assert.Contains("\"standDown\":false", line, StringComparison.Ordinal);
    }

    [Fact]
    public void Routing_ForACompoundCommandWithOneDeniedSegment_NamesTheAllowedRemainderToReIssue()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "echo done > out.txt && git tag --list && gh auth status" },
            Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Null(verdict.Rewrite);
        Assert.Contains("history tags=true", verdict.Routing!, StringComparison.Ordinal);
        Assert.Contains("echo done > out.txt && gh auth status", verdict.Routing!, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sleep 90")]
    [InlineData("sleep 300 && echo done")]
    public void Bash_WithABareSleep_IsDeniedBecauseWaitingIsNotWork(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.Contains("END THE TURN", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("while :; do [ -f out.txt ] && break; kill -0 $PID || break; sleep 1; done")]
    [InlineData("until curl -sf http://localhost:5000/health; do sleep 5; done")]
    public void Bash_WithASleepInsideALoop_IsAllowedBecauseThatIsTheGuardedShape(string command) => Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Theory]
    [InlineData("git commit -m \"deny a bare sleep in the guard\"")]
    [InlineData("gh release create v1.0.0 --notes \"sleep 90 is now denied\"")]
    public void Bash_MentioningSleepOnlyInsideQuotes_IsAllowed(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Theory]
    [InlineData("docker run -d alpine sleep 3600")]
    [InlineData("kubectl run tmp --image=busybox -- sleep infinity")]
    [InlineData("python sleep.py")]
    [InlineData("ssh host sleep 1")]
    [InlineData("timeout 30 sleep 5")]
    public void Bash_WithSleepAsAFileOrAnArgument_IsAllowedBecauseOnlyTheCommandWordCounts(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Fact]
    public void Bash_NamingSleepInAnArgumentOfAReplacedCommand_KeepsTheReplacementRouting()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "dotnet test --filter Sleep" },
            Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Equal("run_tests", verdict.Routing);
    }

    [Fact]
    public void Routing_ForACompoundCommandThatIsNotAllAnded_DoesNotOfferTheRemainderAsAStandaloneCommand()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "cat src/App/OrderService.cs | wc -l" },
            Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.DoesNotContain("re-issue the allowed remainder", verdict.Routing!, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_ForAStrippableBatch_RewritesItInsteadOfDenyingTheWholeCommand()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "git add src; git commit -m \"x\"; git show --stat HEAD" },
            Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Equal("git add src; git commit -m \"x\"", verdict.Rewrite);
        Assert.Contains("the rest of it RAN", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("'git show --stat HEAD'", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("NO part of the command ran", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_ForAStrippableBatch_NamesTheTerseCallAndNoReIssueClause()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "git fetch origin; git tag --list; gh auth status" },
            Fixtures.RepositoryRoot);

        Assert.Equal("history tags=true", verdict.Routing);
        Assert.Equal("git fetch origin; gh auth status", verdict.Rewrite);
    }

    [Fact]
    public void Guard_ForAStrippableBatch_DropsTheWholePipelineHoldingTheDeniedStage()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "git branch -a; git status --short | head -20" },
            Fixtures.RepositoryRoot);

        Assert.Equal("git branch -a", verdict.Rewrite);
    }

    [Fact]
    public void Guard_ForAStrippableBatch_KeepsThePipesAndMarkersOfTheCommandsItLetsRun()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "git branch -a | head -40; echo mid; git log --oneline -3; git remote -v" },
            Fixtures.RepositoryRoot);

        Assert.Equal("git branch -a | head -40; echo mid; git remote -v", verdict.Rewrite);
    }

    [Fact]
    public void Guard_ForAStrippableBatchSeparatedBySemicolons_KeepsTheSeparator()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "npm test; git log --oneline -3; npm run lint" },
            Fixtures.RepositoryRoot);

        Assert.Equal("npm test; npm run lint", verdict.Rewrite);
    }

    [Fact]
    public void Guard_ForABatchWhoseEveryCommandIsReplaced_DeniesItWhole()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "git status --short && git diff --stat" },
            Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Null(verdict.Rewrite);
        Assert.Contains("NO part of the command ran", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("for f in a b; do echo hi; done; git log --oneline -3")]
    [InlineData("git branch -a && git fetch || git log --oneline -3")]
    [InlineData("cat <<EOF && git log --oneline -3")]
    [InlineData("sort <<< input && git log --oneline -3")]
    [InlineData("echo hi > && git log --oneline -3")]
    [InlineData("echo hi >&- && git log --oneline -3")]
    [InlineData("echo $(date) && git log --oneline -3")]
    [InlineData("(echo hi) && git log --oneline -3")]
    [InlineData("git log --oneline -3 && echo hi & echo bye")]
    [InlineData("git log --oneline -3 # && echo hi")]
    [InlineData("cat Foo.cs \\\n  Bar.txt && echo hi")]
    [InlineData("echo a\\;git log --oneline -3 && echo hi")]
    [InlineData("test -f foo ; dotnet build && rm -rf artifacts")]
    [InlineData("git log --oneline -3\nnpm test &&\nnpm publish")]
    [InlineData("git commit -q -F - <<EOF\nsubject\nEOF\ngit log --oneline -3")]
    [InlineData("git commit -q -F - <<'EOF'\nsubject\ngit log --oneline -3")]
    [InlineData("bash <<'EOF'\necho hi\nEOF\ngit log --oneline -3")]
    [InlineData("git log --oneline -3 && npm test ${X:-$(date)}")]
    [InlineData("git log --oneline -3 && echo $1 && npm test")]
    [InlineData("git log --oneline -3 && npm test $'a;b'")]
    [InlineData("git commit -q -F - <<'EOF' && git log --oneline -3\nsubject\nEOF")]
    [InlineData("python3 - <<'EOF'; git status\nprint(1)\nEOF")]
    [InlineData("tee notes.md <<'EOF' | git log --oneline -3\nbody\nEOF")]
    [InlineData("git commit -q -F - <<'EOF'\r\nsubject\r\nEOF\r\ngit log --oneline -3")]
    [InlineData("cat src/Foo.cs; cp $_ /tmp/x")]
    [InlineData("git log --oneline -3\necho $LINENO")]
    [InlineData("git add x && cat README.md 2>/dev/null")]
    [InlineData("git add x && sed -n 1,5p README.md")]
    [InlineData("cd src && cat appsettings.json")]
    [InlineData("git status && git commit -m x")]
    [InlineData("git commit -m x || git status")]
    [InlineData("(git status; git commit -m x)")]
    [InlineData("grep -q TODO README.md && rm README.md")]
    [InlineData("npm test & > x.txt; git log --oneline -3")]
    public void Guard_ForABatchWhoseShapeCannotBeRewrittenSoundly_DeniesItWhole(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Null(verdict.Rewrite);
    }

    [Theory]
    [InlineData("cd {0} && grep -n ERROR log.txt")]
    [InlineData("cd {0} && grep -nE \"\\| (ERROR|WARN|FATAL)|Exception\" log.txt")]
    [InlineData("cd {0} && mkdir -p unpacked && ls -la unpacked")]
    public void Guard_ForARelativeOperandAfterACdToAnOutOfTreeDirectoryNotCreatedYet_JudgesItThereAndAllowsIt(string shape)
    {
        var command = string.Format(CultureInfo.InvariantCulture, shape, "/tmp/terse-missing-" + Guid.NewGuid().ToString("N"));

        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("cd {0}; grep -n ERROR appsettings.json")]
    [InlineData("cd src/terse-not-there-yet && cat appsettings.json")]
    public void Guard_ForACdThatCannotMoveTheShellOutOfTheTree_StillJudgesTheOperandInTheTree(string shape)
    {
        var command = string.Format(CultureInfo.InvariantCulture, shape, "/tmp/terse-missing-" + Guid.NewGuid().ToString("N"));

        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
    }

    [Theory]
    [InlineData("git stash show --include-untracked --name-only stash@{0}; git status --short", "git stash show --include-untracked --name-only stash@{0}")]
    [InlineData("git rev-parse HEAD@{1}; git status --short", "git rev-parse HEAD@{1}")]
    [InlineData("git rev-parse @{u}; git status --short", "git rev-parse @{u}")]
    public void Guard_ForAGitRevisionCarryingABrace_TreatsItAsOneOpaqueWordAndStripsOnlyTheReplacedPart(string command, string rewrite)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Equal(rewrite, verdict.Rewrite);
    }

    [Theory]
    [InlineData("echo a@{b,c}; git status --short")]
    [InlineData("echo a@{b..d}; git status --short")]
    public void Guard_ForABraceExpansionAfterAnAt_KeepsDenyingTheBatchWhole(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Null(verdict.Rewrite);
    }

    [Theory]
    [InlineData("git show HEAD:src/Foo.cs | cmp - src/Foo.cs")]
    [InlineData("git show HEAD:src/Foo.cs | sha256sum")]
    [InlineData("git show HEAD:src/Foo.cs | git hash-object --stdin")]
    [InlineData("git show HEAD:src/Foo.cs | sed 's/a/b/' | git hash-object -w --stdin")]
    [InlineData("git show HEAD:src/Foo.cs | tr -d '\\r' | sha256sum")]
    [InlineData("F=src/Foo.cs; git show \"stash@{0}^3:$F\" | cmp - \"$F\" && rm \"$F\"")]
    public void Guard_ForARevisionReadPipedIntoAByteComparison_AllowsIt(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("git show HEAD:src/Foo.cs | head -5")]
    [InlineData("git show HEAD:src/Foo.cs | sed 's/a/b/' | head -5")]
    [InlineData("git show HEAD:src/Foo.cs | tee /dev/stderr | sha256sum")]
    [InlineData("git show HEAD:src/Foo.cs | awk '{print > \"/dev/stderr\"}' | md5sum")]
    [InlineData("git show HEAD:src/Foo.cs | cmp -l - src/Foo.cs")]
    [InlineData("git show HEAD:src/Foo.cs | cmp --verbose - src/Foo.cs")]
    [InlineData("git show HEAD:src/Foo.cs | git hash-object -w src/Foo.cs")]
    [InlineData("git show HEAD:src/Foo.cs")]
    public void Guard_ForARevisionReadThatStillReachesTheScreen_KeepsDenyingIt(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
    }

    [Fact]
    public void Guard_ForATextReadOfAVariableThisCommandNeverAssigns_DeniesItNamingTheVariable()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "ls -la \"$T\"" }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Contains("'$T' is not assigned in this command", verdict.Reason, StringComparison.Ordinal);
        Assert.True(ToolGuard.Unjudged(verdict));
    }

    [Fact]
    public void Guard_ForASedOfAVariableThisCommandNeverAssigns_NamesNoReplacementCallCarryingTheVariable()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "sed -i \"s/a/b/\" \"$S/t.py\"" }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Contains("'$S/t.py' is not assigned in this command", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("$S", verdict.Routing ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain("$S", verdict.Replaces ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_ForATextReadOfALiteralPathInsideTheTree_DeniesItWithoutAnUnassignedNote()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "ls -la src" }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.False(ToolGuard.Unjudged(verdict));
    }

    [Fact]
    public void Guard_ForAWriteOfACSharpFileWhoseDirectorySitsInNoDotNetTree_AllowsIt()
    {
        var directory = Directory.CreateTempSubdirectory("terse-untreed-");

        try
        {
            var verdict = ToolGuard.Inspect("Write", new JsonObject { ["file_path"] = Path.Combine(directory.FullName, "Blob.cs") });

            Assert.False(verdict.Denied, verdict.Reason);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Guard_ForAWriteOfACSharpFileInsideADotNetTree_KeepsDenyingIt()
    {
        var verdict = ToolGuard.Inspect("Write", new JsonObject { ["file_path"] = Path.Combine(Fixtures.RepositoryRoot, "src", "TerseSharp.Core", "Blob.cs") });

        Assert.True(verdict.Denied);
    }

    [Theory]
    [InlineData("git status --short && git stash push -u -m \"msg\" -- src/a.cs")]
    [InlineData("dotnet test && git push")]
    [InlineData("git fetch && git status --short && git pull")]
    public void Guard_ForAnAndChainCarryingAReplacedLink_DeniesItWholeInsteadOfUngatingTheRest(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Null(verdict.Rewrite);
        Assert.Contains("an '&&' chain", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_ForASemicolonBatchCarryingAReplacedLink_StillStripsOnlyThatLink()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git stash list; git status --short" }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Equal("git stash list", verdict.Rewrite);
    }

    [Fact]
    public void Render_ForAStrippableBatch_EmitsUpdatedInputAndNoPermissionDecision()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "git branch -a; git log --oneline -3; git remote -v" },
            Fixtures.RepositoryRoot);

        var hook = JsonNode.Parse(ToolGuard.Render(verdict))!["hookSpecificOutput"]!.AsObject();

        var command = hook["updatedInput"]!["command"]!.GetValue<string>();

        Assert.EndsWith("' >&2\ngit branch -a; git remote -v", command, StringComparison.Ordinal);
        Assert.StartsWith("printf '%s\\n' 'terse guard: part of this command was removed and did NOT run - call instead: history", command, StringComparison.Ordinal);
        Assert.False(hook.ContainsKey("permissionDecision"));
        Assert.Contains("history", hook["additionalContext"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ForACommandThatCannotBeSplit_StillEmitsADenyDecision()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "git fetch origin || git log --oneline -3" },
            Fixtures.RepositoryRoot);

        var hook = JsonNode.Parse(ToolGuard.Render(verdict))!["hookSpecificOutput"]!.AsObject();

        Assert.Equal("deny", hook["permissionDecision"]!.GetValue<string>());
        Assert.False(hook.ContainsKey("updatedInput"));
    }

    [Fact]
    public void Entry_ForAStrippableBatch_RecordsTheRewriteRatherThanAPlainDenial()
    {
        const string payload = """
            {
              "tool_name": "Bash",
              "session_id": "s-1",
              "tool_input": { "command": "git branch -a; git log --oneline -3" }
            }
            """;

        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "git branch -a; git log --oneline -3" },
            Fixtures.RepositoryRoot);

        var line = ToolGuard.Entry(payload, verdict);

        Assert.Contains("\"denied\":false", line, StringComparison.Ordinal);
        Assert.Contains("\"rewrite\":\"git branch -a\"", line, StringComparison.Ordinal);
        Assert.Contains("\"standDown\":false", line, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_ForAStrippableBatch_StillRewritesAWindowsPathThatIsNotAnEscape()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "gh run list; cat src\\App\\Notes.txt; git log --oneline -3" },
            Fixtures.RepositoryRoot);

        Assert.Equal("gh run list", verdict.Rewrite);
        Assert.Contains("cat src\\App\\Notes.txt", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("git log --oneline -3", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_ForAStrippableBatch_StillRewritesAcrossABlankLine()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "git log --oneline -3\n\nnpm test\nnpm pack" },
            Fixtures.RepositoryRoot);

        Assert.Equal("npm test\nnpm pack", verdict.Rewrite);
    }

    [Fact]
    public void LockHolders_LiveTestRun_FindsTheHostThisRunLivesInWhenItRunsOutOfThisTree()
    {
        var self = Environment.ProcessPath ?? string.Empty;

        var hosted = self.Length > 0
            && Path.GetFileNameWithoutExtension(self).Contains("test", StringComparison.OrdinalIgnoreCase)
            && PathBoundary.Contains(AppContext.BaseDirectory, self);

        Assert.Equal(hosted, LockHolders.LiveTestRun(AppContext.BaseDirectory) is not null);
        Assert.Null(LockHolders.LiveTestRun(Path.Combine(Path.GetTempPath(), "terse-no-such-tree")));
    }

    [Fact]
    public void LockHolders_LiveTestRun_WithNoRoot_AnswersNothingRatherThanScanningEveryProcess() =>
        Assert.Null(LockHolders.LiveTestRun(string.Empty));

    [Fact]
    public void Guard_ForADeniedUnfenceableCompound_StillNamesEverySegmentNothingReplaces()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "git tag --list \"v*\" | tail -3 && echo $(git rev-parse HEAD)" });

        Assert.True(verdict.Denied);
        Assert.Contains("history tags=true", verdict.Routing, StringComparison.Ordinal);
        Assert.Contains("re-issue the allowed remainder in Bash, only if the replaced part before it held", verdict.Routing, StringComparison.Ordinal);
        Assert.Contains("echo $(git rev-parse HEAD)", verdict.Routing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git describe")]
    [InlineData("git describe --tags --long")]
    public void Guard_ForAGitDescribe_NamesHistoryDescribe(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.Contains("history describe=true", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git tag -a v1.0.0 -m release")]
    [InlineData("git blame src/App/Program.cs")]
    public void Guard_ForAGitCommandNoToolReplaces_LeavesItAloneBesideDescribe(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Theory]
    [InlineData("git describe --abbrev=0 --match v*")]
    [InlineData("git describe --tags 8f2ab21")]
    [InlineData("git describe --contains HEAD")]
    public void Guard_ForADescribeFormHistoryCannotAnswer_LeavesItAlone(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Fact]
    public void Guard_WhenACompoundCannotBeFenced_NamesTheSegmentThatForcedTheWholeRefusal()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "git add IMPROVEMENTS.md && git commit -q -F - <<'EOF'\nsubject\nEOF\n&& git status" },
            Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Null(verdict.Rewrite);
        Assert.Contains("NO part of the command ran, because it carries", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("at offset", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("re-issue that ONE segment on its own", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_WhenACompoundIsFenced_DeniesWithoutNamingAnUnfenceableSegment()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "git status; echo finished" },
            Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.DoesNotContain("because it carries", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("VAR=\"$(cat secrets-file)\" dotnet test tests/Some.Tests.csproj", "run_tests")]
    [InlineData("PAGER=$(which less) dotnet build", "build")]
    public void Inspect_ForACommandSubstitutionThatShadowsTheRealCommand_RoutesTheOuterCommandInstead(string command, string routing)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.Equal(routing, verdict.Routing);
    }

    [Fact]
    public void Inspect_ForAReplacedCommandCarryingAnFdDuplication_StripsItInsteadOfRefusingTheWholeCommand()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "dotnet build 2>&1; npm test" });

        Assert.True(verdict.Denied);
        Assert.Contains("build", verdict.Routing ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("npm test", verdict.Rewrite ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_ForAReplacedCommandCarryingAFileRedirection_StripsItWithItsRedirect()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "dotnet build > build.log; npm test" });

        Assert.True(verdict.Denied);
        Assert.Equal("npm test", verdict.Rewrite);
    }

    [Theory]
    [InlineData("grep -rn \"OrderService\" src/")]
    [InlineData("cat appsettings.json")]
    [InlineData("ls src")]
    [InlineData("head -20 build.log")]
    [InlineData("grep -rn TODO docs/")]
    [InlineData("ls src/App")]
    [InlineData("find . -name \"*.md\"")]
    public void Inspect_ForAShellTextToolInADotNetTree_DeniesItEvenWhenNoDotNetFileIsNamed(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Environment.CurrentDirectory);

        Assert.True(verdict.Denied, command);
        Assert.True(verdict.Routing is { Length: > 0 }, command);
    }

    [Theory]
    [InlineData("grep -rn \"handler\" src/")]
    [InlineData("cat package.json")]
    public void Inspect_ForAShellTextToolOutsideEveryDotNetTree_StillAllowsIt(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Path.GetTempPath()).Denied, command);

    [Theory]
    [InlineData("git branch -a | head -40")]
    [InlineData("gh run list | tail -5")]
    public void Inspect_ForATextToolReadingStdinInAPipeline_StillAllowsIt(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Environment.CurrentDirectory).Denied, command);

    [Theory]
    [InlineData("dotnet --list-sdks | grep 10.0")]
    [InlineData("git branch -a | grep feature")]
    [InlineData("ps aux | grep terse")]
    [InlineData("env | grep TERSE")]
    [InlineData("dotnet --list-runtimes | grep NETCore.App")]
    [InlineData("ps aux | grep terse.dll")]
    [InlineData("docker ps | grep app.exe")]
    [InlineData("sed -n '1,10p'")]
    public void Inspect_ForAPatternMatchOnAPipeInADotNetTree_StillAllowsIt(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Environment.CurrentDirectory).Denied, command);

    [Theory]
    [InlineData("git log origin/main", "history")]
    [InlineData("git diff release/1.2", "diff_symbols")]
    public void Inspect_ForAGitRefThatLooksLikeAPath_DoesNotTranslateItIntoAPathArgument(string command, string routing)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.Equal(routing, verdict.Routing);
    }

    [Theory]
    [InlineData("$(cat src/App/Notes.cs) later")]
    [InlineData("FOO=$(cat src/App/Notes.cs) later")]
    public void Inspect_ForASubstitutionThatIsItselfTheReplacedCommand_StillDenies(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Theory]
    [InlineData("for i in 1 2; do echo $i; done && sleep 300")]
    [InlineData("while :; do kill -0 $PID; done; sleep 120")]
    public void Bash_WithASleepAfterTheLoopHasClosed_IsDeniedInsteadOfReadingTheKeywordAsCover(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Theory]
    [InlineData("while :; do kill -0 $PID || break; sleep 1; done")]
    [InlineData("for i in 1 2 3; do sleep 1; done")]
    public void Bash_WithASleepBeforeTheLoopCloses_StaysAllowed(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Fact]
    public async Task LockHolders_Scanned_FindsTheProcessesMappingThisTreeAndAnswersNothingOutsideIt()
    {
        var scanned = await LockHolders.ScannedAsync(AppContext.BaseDirectory, TestContext.Current.CancellationToken);

        Assert.Contains("holder pid=" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture), scanned, StringComparison.Ordinal);
        Assert.Contains("maps=", scanned, StringComparison.Ordinal);
        Assert.Equal(string.Empty, await LockHolders.ScannedAsync(string.Empty, TestContext.Current.CancellationToken));
        Assert.Equal(string.Empty, await LockHolders.ScannedAsync(Path.Combine(Path.GetTempPath(), "terse-no-such-tree"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task StillLocked_WithNoNamedHolder_ScansForThemInServerInsteadOfDelegatingToAShell()
    {
        var note = await TerseSharp.Server.Tools.BuildTools.StillLockedAsync("build", "MSB3021: Unable to copy file, access is denied.", AppContext.BaseDirectory, TestContext.Current.CancellationToken);

        Assert.DoesNotContain("list the holders yourself", note, StringComparison.Ordinal);
        Assert.Contains("HEURISTIC", note, StringComparison.Ordinal);
        Assert.Contains("holder pid=", note, StringComparison.Ordinal);
        Assert.Contains("do not list them again in a shell", note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git blame src/App/OrderService.cs", "no-tool git blame")]
    [InlineData("git commit -m x", "no-tool git commit")]
    [InlineData("dotnet restore", "no-tool dotnet restore")]
    public void Inspect_WhenItAllowsACommandItCouldHaveReplacedInADotNetTree_RecordsThatNoToolServesIt(string command, string allowance)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.False(verdict.Denied);
        Assert.Equal(allowance, verdict.Allowance);
    }

    [Fact]
    public void Inspect_WhenItAllowsAReplaceableCommandOutsideADotNetTree_RecordsThatTheCwdWasNotRecognised()
    {
        var outside = Path.Combine(Path.GetTempPath(), "terse-not-a-dotnet-tree");
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "grep -rn TODO notes.txt" }, outside);

        Assert.False(verdict.Denied);
        Assert.Equal("cwd-not-dotnet", verdict.Allowance);
    }

    [Fact]
    public void Inspect_ForACommandNothingCouldReplace_RecordsNoAllowanceAtAll()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "npm install" });

        Assert.False(verdict.Denied);
        Assert.Null(verdict.Allowance);
    }

    [Fact]
    public void GuardLogEntry_ForAnAllowedReplaceableCommand_CarriesTheAllowanceSoAScanCanSeparateTheCases()
    {
        var payload = "{\"tool_name\":\"Bash\",\"tool_input\":{\"command\":\"git blame src/App/OrderService.cs\"}}";
        var entry = ToolGuard.Entry(payload, ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git blame src/App/OrderService.cs" }));

        Assert.Contains("\"allowance\":\"no-tool git blame\"", entry, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_ForATextReadOfAPathOutsideTheTree_AllowsItInsteadOfDenyingWhatIsNotDotNetSource()
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var outside = Path.Combine(Path.GetTempPath(), "terse-guard-probe.output");
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "cat " + outside }, root);

        Assert.False(verdict.Denied, verdict.Reason);
        Assert.Equal("no-tool cat", verdict.Allowance);
    }

    [Fact]
    public void Inspect_ForATextReadOfAPathInsideTheTree_SaysItWasJudgedInsideTheTree()
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var inside = Path.Combine(root, "notes.txt");
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "cat " + inside }, root);

        Assert.True(verdict.Denied);
        Assert.Contains("judged inside the .NET tree", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("is C#/.NET source", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("OUTSIDE that tree", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("powershell -NoProfile -Command \"Start-Sleep -Seconds 900\"")]
    [InlineData("pwsh -Command \"Start-Sleep -s 30; Write-Output done\"")]
    public void Inspect_ForAPowerShellHostedSleep_Denies(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Theory]
    [InlineData("powershell -NoProfile -Command \"while ($true) { Start-Sleep -Milliseconds 200 }\"")]
    [InlineData("powershell -NoProfile -Command \"Get-Process | Format-Table\"")]
    public void Inspect_ForAPowerShellCallNothingReplaces_Allows(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Theory]
    [InlineData("TaskOutput")]
    [InlineData("TaskList")]
    public void Inspect_ForABackgroundPoll_AllowsTheCallButStandsDownWithTheMeasuredCost(string tool)
    {
        var verdict = ToolGuard.Inspect(tool, new JsonObject { ["task_id"] = "t-1" });

        Assert.False(verdict.Denied, tool);
        Assert.NotEmpty(verdict.Reason);
        Assert.Contains("re-invokes you", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("end the turn", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_ForAToolNothingReplaces_StaysSilent()
    {
        var verdict = ToolGuard.Inspect("WebFetch", new JsonObject { ["url"] = "https://example.com" });

        Assert.False(verdict.Denied);
        Assert.Empty(verdict.Reason);
    }

    [Fact]
    public void Render_ForABackgroundPoll_CarriesTheStandDownReasonTheAgentActuallyReceives()
    {
        var rendered = ToolGuard.Render(ToolGuard.Inspect("TaskOutput", new JsonObject { ["task_id"] = "t-1" }));

        Assert.NotEqual("{}", rendered);
        Assert.Contains("hookSpecificOutput", rendered, StringComparison.Ordinal);
        Assert.Contains("additionalContext", rendered, StringComparison.Ordinal);
        Assert.Contains("end the turn", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("\"permissionDecision\"", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ForAnAllowedCallWithNothingToSay_StaysAnEmptyObject()
    {
        var rendered = ToolGuard.Render(ToolGuard.Inspect("WebFetch", new JsonObject { ["url"] = "https://example.com" }));

        Assert.Equal("{}", rendered);
    }

    [Fact]
    public void Inspect_ForATextReadMixingAnOutsidePathWithARelativeRepoFile_DoesNotClaimEverythingIsOutside()
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var outside = Path.Combine(Path.GetTempPath(), "terse-guard-probe.output");
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "cat " + outside + " README.md" }, root);

        Assert.True(verdict.Denied);
        Assert.DoesNotContain("OUTSIDE that tree", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("judged inside the .NET tree", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("powershell -NoProfile -Command \"Get-Content C:\\logs\\sleep.txt\"")]
    [InlineData("powershell -NoProfile -Command \"Get-Content sleep.log\"")]
    public void Inspect_ForAPowerShellReadOfAPathWhoseStemIsSleep_IsNotTreatedAsAWait(string command) =>
        Assert.DoesNotContain(
            "waiting is not work",
            ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Reason,
            StringComparison.Ordinal);

    [Fact]
    public async Task LockHolders_ForThisProcess_ReportsItsAgeAndItsCommandLineTail()
    {
        var pid = Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var output = "MSB3027: Could not copy \"terse.dll\". The file is locked by: \"testhost (" + pid + ")\"";
        var described = await LockHolders.DescribeAsync(output, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains(" age=", described, StringComparison.Ordinal);

        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
            Assert.Contains(" cmd=", described, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("echo finished > out.txt; git log --oneline -3", "echo finished > out.txt")]
    [InlineData("sort < in.txt > out.txt; grep foo out.txt", "sort < in.txt > out.txt")]
    [InlineData("grep foo src > hits.txt; gh auth status", "gh auth status")]
    [InlineData("echo a 2> err.txt; git status", "echo a 2> err.txt")]
    [InlineData("npm test >> all.log; git log --oneline -2", "npm test >> all.log")]
    [InlineData("npm test &> all.log; git log --oneline -2", "npm test &> all.log")]
    [InlineData("npm test &>> all.log; git log --oneline -2", "npm test &>> all.log")]
    public void Guard_ForABatchWithAPlainRedirect_StripsTheReplacedPipelinesAndRunsTheRest(string command, string rewrite)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Equal(rewrite, verdict.Rewrite);
        Assert.DoesNotContain("NO part of the command ran", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("> build.log dotnet build TerseSharp.slnx")]
    [InlineData(">build.log dotnet build TerseSharp.slnx")]
    [InlineData("2> err.log dotnet test")]
    [InlineData(">> build.log dotnet format")]
    [InlineData("10> f dotnet test")]
    [InlineData("<<< word dotnet clean")]
    [InlineData("<< EOF dotnet build")]
    public void Inspect_ForAReplacedCommandBehindALeadingRedirect_Denies(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied);

    [Theory]
    [InlineData("> out.log npm run build")]
    [InlineData("2> err.log git commit -m fix")]
    public void Inspect_ForAnUnreplacedCommandBehindALeadingRedirect_StillAllows(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied);

    [Theory]
    [InlineData("git ls-remote --tags")]
    [InlineData("git ls-remote --tags origin")]
    [InlineData("git ls-remote --refs --tags origin")]
    public void Inspect_ForARemoteTagListing_NamesHistoryRemoteTags(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.Contains("history tags=true remote=true", verdict.Reason, StringComparison.Ordinal);
        Assert.Equal("history tags=true remote=true", verdict.Routing);
    }

    [Theory]
    [InlineData("git ls-remote --tags upstream")]
    [InlineData("git ls-remote --heads origin")]
    [InlineData("git ls-remote --tags --heads origin")]
    public void Inspect_ForARemoteListingHistoryCannotAnswer_LeavesItAlone(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Theory]
    [InlineData("tail -5 notes/scan.out")]
    [InlineData("cat src/App/OrderService.cs")]
    public void Inspect_ForAShellTextReadWhoseOperandIsInsideTheDotNetTree_StillDenies(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied, command);

    [Fact]
    public void Inspect_ForAShellRedirectThatWritesACSharpFile_NamesWriteTextRatherThanAReadTool()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "cat > fixtures/Region/RegionTail.cs <<'EOF'" });

        Assert.True(verdict.Denied);
        Assert.Contains("write_text", verdict.Routing, StringComparison.Ordinal);
        Assert.Contains("force=true", verdict.Routing, StringComparison.Ordinal);
        Assert.DoesNotContain("get_file_outline", verdict.Routing, StringComparison.Ordinal);
        Assert.Contains("write_text", verdict.Replaces, StringComparison.Ordinal);
        Assert.Contains("WRITES", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("cat src/App/OrderService.cs > /dev/null")]
    [InlineData("cat src/App/OrderService.cs > out.txt")]
    public void Inspect_ForAShellReadThatMerelyRedirectsItsOutput_StillNamesTheReadTool(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.Contains("get_file_outline", verdict.Routing, StringComparison.Ordinal);
        Assert.DoesNotContain("write_text", verdict.Routing, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_ForAGluedShellRedirectThatWritesACSharpFile_StillNamesWriteText()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "cat >fixtures/Region/RegionTail.cs" });

        Assert.True(verdict.Denied);
        Assert.Contains("write_text", verdict.Routing, StringComparison.Ordinal);
        Assert.Contains("force=true", verdict.Routing, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_ForAListingRedirectedIntoAFile_NamesFindFilesRatherThanWriteText()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "ls src/App/*.cs > listing.txt" });

        Assert.True(verdict.Denied);
        Assert.DoesNotContain("write_text", verdict.Routing, StringComparison.Ordinal);
        Assert.Contains("find_files", verdict.Replaces, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_ForADiffOfANonCSharpPath_NamesDiffTextRatherThanDiffSymbols()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git diff -- src/App/App.csproj" });

        Assert.Contains("use diff_text for that path", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("use diff_symbols", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_ForADiffOfACSharpPath_StillNamesDiffSymbols()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git diff -- src/App/OrderService.cs" });

        Assert.Contains("diff_symbols", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git diff -p --stat")]
    [InlineData("git diff --patch --numstat")]
    [InlineData("git diff --unified=5 --stat")]
    public void Guard_ForADiffAskingForHunkTextBesideCounts_DoesNotRouteToTheCountsTool(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.DoesNotContain("changed_files", verdict.Routing ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git diff --stat=200")]
    [InlineData("dotnet vstest --ListTests")]
    public void Guard_ForAFlagSpelledTheOtherWay_StillRoutesToTheListingTool(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied, command);
        Assert.True(
            (verdict.Routing ?? string.Empty).StartsWith("changed_files", StringComparison.Ordinal)
            || (verdict.Routing ?? string.Empty).StartsWith("list_tests", StringComparison.Ordinal),
            command + " routed to " + verdict.Routing);
    }

    [Fact]
    public async Task Inspect_ForATextCommandFedByAPipeWithNoPathOperand_AllowsItInsideADotNetTree()
    {
        var (dotnet, _) = await TreesAsync();

        foreach (var command in new[]
        {
            "gh run view 42 --log 2>&1 | grep -iE \"error|failed\" | head -15",
            "gh run view 42 --log | grep -i failure",
        })
        {
            var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, dotnet);

            Assert.False(verdict.Denied, NotHermetic(dotnet, verdict.Reason));
        }
    }

    [Fact]
    public void Guard_ForABatchWhoseOnlyUnreplacedPartsAreEchoFraming_DeniesItWholeInsteadOfRunningTheLabels()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "echo '=== log' && git show --stat HEAD && echo '=== tags' && git tag --list" },
            Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Null(verdict.Rewrite);
        Assert.Contains("NO part of the command ran", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_ForABatchWithRealWorkBesideItsEchoFraming_StillRewritesIt()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "echo '=== push'; git push; git show --stat HEAD" },
            Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Equal("echo '=== push'; git push", verdict.Rewrite);
    }

    [Fact]
    public void Guard_ForABatchWhoseEchoFeedsAPipe_StillRewritesItBecauseThatEchoIsNotFraming()
    {
        var verdict = ToolGuard.Inspect(
            "Bash",
            new JsonObject { ["command"] = "echo y | gh auth status; git show --stat HEAD" },
            Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Equal("echo y | gh auth status", verdict.Rewrite);
    }

    [Theory]
    [InlineData("gh run view 1 --log-failed 2>&1 | grep -E \"error CS|Failed ToolGuardTests.cs\" | head -60")]
    [InlineData("gh run view 1 --log-failed | grep \"OrderService.cs\"")]
    [InlineData("ps aux | grep -i \"Program.cs\" | head -5")]
    [InlineData("gh run view 1 --log-failed | grep -e \"error CS\" -e \"OrderService.cs failed\" | head -40")]
    [InlineData("gh run view 1 --log-failed | grep --regexp \"error CS\" --regexp \"OrderService.cs\" | head -40")]
    [InlineData("gh run view 1 --log-failed | grep -ie \"error CS\" -e \"Program.cs\"")]
    [InlineData("gh run view 36233328021 --log-failed 2>&1 | grep -A 25 \"RunsAgainInsteadOfReplayingStale \\[FAIL\\]\" | cut -c 60- | head -40")]
    public void Inspect_ForAPipeFedPatternThatNamesDotNetSource_AllowsItBecauseItReadsStdin(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Environment.CurrentDirectory).Denied, command);

    [Theory]
    [InlineData("grep -E \"error CS|Failed ToolGuardTests.cs\"")]
    [InlineData("gh run list | grep -rn \"OrderService.cs\"")]
    [InlineData("gh run list | grep \"x\" src/App/OrderService.cs")]
    [InlineData("gh run list | grep -f Patterns.cs")]
    [InlineData("gh run list | grep \"$(cat Program.cs)\"")]
    [InlineData("gh run list | grep \"x\" > Program.cs")]
    [InlineData("gh run list | grep \"x\" < Program.cs")]
    [InlineData("gh run list | sed 'r src/Foo.cs'")]
    [InlineData("gh run list | awk 'BEGIN{system(\"cat Foo.cs\")}'")]
    [InlineData("gh run list | grep -d recurse --regexp=Foo.cs")]
    [InlineData("gh run list | grep -e x -e y src/App/OrderService.cs")]
    [InlineData("gh run list | grep -e x Program.cs")]
    [InlineData("gh run list | grep -e x -f Patterns.cs")]
    [InlineData("gh run list | cat -e Program.cs")]
    public void Inspect_ForATextToolThatReachesDotNetSourceBesideAPipe_StillDeniesIt(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Environment.CurrentDirectory).Denied, command);

    [Theory]
    [InlineData("wc -c ~/terse-guard-probe/hooks.md")]
    [InlineData("find ~/.claude/projects -name '*.jsonl'")]
    [InlineData("cat $HOME/terse-guard-probe/notes.md")]
    [InlineData("cat ${HOME}/terse-guard-probe/notes.md")]
    public void Inspect_ForAHomeRelativePathOutsideTheTree_AllowsItLikeItsAbsoluteSpelling(string command)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.False(verdict.Denied, verdict.Reason);
        Assert.StartsWith("no-tool ", verdict.Allowance, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("TOKEN=$(cat ~/notes.txt 2>/dev/null); echo ok")]
    [InlineData("TOKEN=$(cat ~/notes.txt 2>&1); echo ok")]
    [InlineData("TOKEN=$(cat ~/notes.txt >/dev/null); echo ok")]
    [InlineData("TOKEN=$(cat ~/notes.txt &>/dev/null); echo ok")]
    [InlineData("TOKEN=$(cat ~/notes.txt); echo ok")]
    [InlineData("cat ~/notes.txt 2>/dev/null")]
    [InlineData("cat ~/notes.txt 2>nul")]
    public void Inspect_ForAHomeRelativeOperandBesideAStreamRedirect_AllowsItLikeTheBareRead(string command)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("cat notes/hooks.md")]
    [InlineData("cat ~bob/notes/hooks.md")]
    [InlineData("cat $HOMEDIR/notes/hooks.md")]
    public void Inspect_ForAPathThatDoesNotExpandToTheUserProfile_StillCountsItAsInsideTheTree(string command)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.True(verdict.Denied, command);
        Assert.Contains("judged inside the .NET tree", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sed -i \"s/rec\\['lines'\\]/rec['n']/\" SCRATCH/extract.py", "no-tool sed")]
    [InlineData("ls \"SCRATCH\" 2>/dev/null", "no-tool ls")]
    [InlineData("grep -n \"a/b\" SCRATCH/notes.log", "no-tool grep")]
    [InlineData("cat SCRATCH/notes.log >SCRATCH/copy.log", "no-tool cat")]
    [InlineData("sed -i -e \"s/a/b/\" SCRATCH/x.py", "no-tool sed")]
    [InlineData("grep -e \"a/b\" SCRATCH/notes.log", "no-tool grep")]
    public void Inspect_ForAScriptOrRedirectThatLooksLikeAPathBesideAnOperandOutsideTheTree_AllowsIt(string template, string allowance)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var scratch = Path.Combine(Path.GetTempPath(), "terse-guard-scratch");
        var command = template.Replace("SCRATCH", scratch, StringComparison.Ordinal);
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.False(verdict.Denied, verdict.Reason);
        Assert.Equal(allowance, verdict.Allowance);
    }

    [Theory]
    [InlineData("sed -i s/a/b/ src/TerseSharp.Core/Errors.cs")]
    [InlineData("ls src 2>/dev/null")]
    [InlineData("ls 2>/dev/null")]
    [InlineData("ls 2> /dev/null")]
    [InlineData("cat README.md")]
    [InlineData("cat README.md 2>/dev/null")]
    [InlineData("sed -i s/a/b/ notes/todo.md")]
    [InlineData("cat SCRATCH/notes.log >notes.md")]
    [InlineData("ls \"$(dirname SCRATCH/a.py)\" 2>/dev/null")]
    [InlineData("TOKEN=$(cat README.md 2>/dev/null); echo ok")]
    [InlineData("grep -eTODO README.md SCRATCH/x.log")]
    [InlineData("sed --expression=s/a/b/ notes/todo.md SCRATCH/x.log")]
    [InlineData("sed -e s/a/b/ notes/todo.md")]
    public void Inspect_ForAnInTreeOperandBesideASinkRedirectOrAnEditScript_StillDeniesItAndNeverRoutesToTheRedirect(string template)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var scratch = Path.Combine(Path.GetTempPath(), "terse-guard-scratch");
        var command = template.Replace("SCRATCH", scratch, StringComparison.Ordinal);
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.True(verdict.Denied, command);
        Assert.DoesNotContain("/dev/null", verdict.Routing, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_ForAnInPlaceSedOfAnInTreeFile_RoutesToTheFileNotTheScript()
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "sed -i s/a/b/ notes/todo.md" }, root);

        Assert.True(verdict.Denied, verdict.Reason);
        Assert.Contains("edit_text path=\"notes/todo.md\"", verdict.Routing, StringComparison.Ordinal);
        Assert.DoesNotContain("s/a/b/", verdict.Routing, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_ForABatchListingASubstitutedDirectory_StripsItAndNeverRoutesToItsRedirect()
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var scratch = Path.Combine(Path.GetTempPath(), "terse-guard-scratch", "a.py");
        var command = "type rg; ls \"$(dirname " + scratch + ")\" 2>/dev/null";
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.True(verdict.Denied, command);
        Assert.Equal("type rg", verdict.Rewrite);
        Assert.DoesNotContain("2>/dev/null", verdict.Routing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("S=\"SCRATCH\"; wc -l \"$S/release-fail.log\"")]
    [InlineData("S=SCRATCH; wc -l ${S}/release-fail.log && tail -5 \"$S/release-fail.log\"")]
    [InlineData("S=\"SCRATCH\"\nwc -l \"$S/release-fail.log\"")]
    public void Inspect_ForAVariableAssignedAPathOutsideTheTreeEarlierInTheCommand_AllowsTheReadThatUsesIt(string template)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var scratch = Path.Combine(Path.GetTempPath(), "terse-guard-scratch");
        var command = template.Replace("SCRATCH", scratch, StringComparison.Ordinal);
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.False(verdict.Denied, verdict.Reason);
        Assert.Equal("no-tool wc", verdict.Allowance);
    }

    [Theory]
    [InlineData("S=SCRATCH; cat '$S/notes.md'")]
    [InlineData("S=SCRATCH cat \"$S/notes.md\"")]
    [InlineData("cat \"$S/notes.md\"; S=SCRATCH")]
    [InlineData("echo x || S=SCRATCH; cat \"$S/notes.md\"")]
    [InlineData("S=$(mktemp -d); cat \"$S/notes.md\"")]
    [InlineData("S=SCRATCH; cat \"$S/OrderService.cs\"")]
    public void Inspect_ForAVariableThatDoesNotSoundlyExpandOutsideTheTree_StillDeniesTheRead(string template)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var scratch = Path.Combine(Path.GetTempPath(), "terse-guard-scratch");
        var command = template.Replace("SCRATCH", scratch, StringComparison.Ordinal);
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.True(verdict.Denied, command);
    }

    [Fact]
    public void Inspect_ForAVariableAssignedADotNetSourcePath_DeniesTheReadThatUsesItWithoutARewrite()
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "F=src/App/OrderService.cs; cat \"$F\"" }, root);

        Assert.True(verdict.Denied, verdict.Reason);
        Assert.Contains("get_file_outline", verdict.Routing, StringComparison.Ordinal);
        Assert.Null(verdict.Rewrite);
    }

    [Theory]
    [InlineData("F=src/App/OrderService.cs; echo x.cs; cat \"$F\"")]
    [InlineData("F=src/App/OrderService.cs; git add src/App/Other.cs; cat \"$F\"")]
    [InlineData("F=src/App/OrderService.cs; echo src/App/OrderService.cs ; cat \"$F\"")]
    public void Inspect_ForAVariableHoldingDotNetSourceBesideAnotherSourceToken_StillDeniesTheRead(string command)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.True(verdict.Denied, command);
    }

    [Theory]
    [InlineData("G=\"a;b\"; F=src/App/OrderService.cs; cat $G; cat \"$F\"")]
    [InlineData("G=\"a | b\"; F=src/App/OrderService.cs; echo $G; cat \"$F\"")]
    [InlineData("G=\"a&&b\"; F=src/App/OrderService.cs; echo $G; wc -l \"$F\"")]
    public void Inspect_ForAVariableWhoseValueCarriesASeparator_StillDeniesTheSourceReadAfterIt(string command)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.True(verdict.Denied, command);
    }

    [Theory]
    [InlineData("F=/tmp/x.log; cat \"$F\"")]
    [InlineData("F=/tmp/x.log; tail -5 \"$F\"")]
    public void Inspect_ForAVariableHoldingNoDotNetSource_KeepsTheVerdictTheUnexpandedCommandHad(string command)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("git diff -U0 -- fixtures > {0}sel.patch")]
    [InlineData("git show HEAD~1:README.md > {0}old.md")]
    [InlineData("git show HEAD~1:src/TerseSharp.Core/Result.cs > {0}old.cs")]
    [InlineData("git diff -U0 -- fixtures >> {0}sel.patch && git apply --cached --unidiff-zero {0}sel.patch")]
    public void Inspect_ForAGitReadWhoseOutputIsRedirectedToAFileOutsideTheSource_AllowsItBecauseNoToolWritesAPatch(string template)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var command = string.Format(CultureInfo.InvariantCulture, template, Path.GetTempPath().Replace('\\', '/'));
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("git show HEAD~1:README.md > src/Old.cs")]
    [InlineData("git diff -U0 -- fixtures")]
    [InlineData("git show HEAD~1:README.md 2> err.txt")]
    public void Inspect_ForAGitReadThatStillReachesTheContextOrWritesSource_StillDeniesIt(string command)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.True(verdict.Denied, command);
    }

    [Theory]
    [InlineData("git diff --ignore-cr-at-eol --numstat")]
    [InlineData("git diff --check")]
    [InlineData("git diff --word-diff -- README.md")]
    [InlineData("git diff -b --stat")]
    public void Inspect_ForAGitDiffFlagNoToolServes_AllowsIt(string command)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Fact]
    public void Inspect_ForAGitDiffIgnoringWhitespace_RoutesToTheToolThatNowTakesIgnoreWhitespace()
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var counting = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git diff -w --numstat" }, root);
        var text = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git diff -w -U0 -- README.md" }, root);

        Assert.True(counting.Denied);
        Assert.Equal("changed_files ignoreWhitespace=true", counting.Routing);
        Assert.True(text.Denied);
        Assert.Equal("diff_text path=README.md ignoreWhitespace=true unified=0", text.Routing);
    }

    [Theory]
    [InlineData("ls .git/rebase-merge")]
    [InlineData("cat .git/rebase-merge/done")]
    [InlineData("head -3 .git/HEAD")]
    public void Inspect_ForATextReadOfGitInternals_AllowsItBecauseTheyAreNotSolutionSource(string command)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("cat /tmp/mine.md")]
    [InlineData("awk '{print $1}' /tmp/sel.patch")]
    [InlineData("grep -c '^@@' /tmp/sel.patch")]
    public void Inspect_ForAGitBashTempPath_AllowsItOnEveryOperatingSystem(string command)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Fact]
    public void Inspect_ForAGitBashDrivePathIntoTheTree_DeniesItOnWindowsWhereItNamesTheTree()
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var posix = "/" + char.ToLowerInvariant(root[0]) + root[2..].Replace('\\', '/') + "/README.md";
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "cat " + posix }, root);

        Assert.Equal(OperatingSystem.IsWindows(), verdict.Denied);
    }

    [Fact]
    public void Routing_ForAnAwkScriptOverATreeFile_NamesReadTextOnThatFileInsteadOfTheScriptAsAQuery()
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "awk '{print $1}' README.md" }, root);

        Assert.True(verdict.Denied);
        Assert.Equal("read_text path=\"README.md\"", verdict.Routing);
    }

    [Theory]
    [InlineData("git diff -w", "diff_text ignoreWhitespace=true")]
    [InlineData("git diff -U0 -- src/X.cs", "diff_text path=src/X.cs unified=0")]
    [InlineData("git diff --cached -w -- src/X.cs", "diff_text staged=true path=src/X.cs ignoreWhitespace=true")]
    [InlineData("git diff -- src/X.cs", "diff_symbols path=src/X.cs")]
    public void Routing_ForAWhitespaceOrContextDiff_NamesTheToolThatDeclaresThoseParameters(string command, string routing)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.True(verdict.Denied);
        Assert.Equal(routing, verdict.Routing);
    }

    [Fact]
    public void Routing_ForACountingDiffWithAContextCount_NamesDiffTextWhichDeclaresUnified()
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git diff --stat -U0" }, root);

        Assert.True(verdict.Denied);
        Assert.Equal("diff_text unified=0", verdict.Routing);
    }

    [Theory]
    [InlineData("true & cat \"src/TerseSharp.Core/Result.cs\"")]
    [InlineData("npm start & git status")]
    [InlineData("for f in src/TerseSharp.Core/*.cs; do cat \"$f\"; done")]
    [InlineData("for f in src/TerseSharp.Core/*.cs; do head -5 ${f}; done")]
    [InlineData("if true; then cat src/TerseSharp.Core/Result.cs; fi")]
    public void Guard_ForACoveredReadBehindABackgroundAmpersandOrInALoop_DeniesItWhole(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied, command);
        Assert.Null(verdict.Rewrite);
        Assert.Contains("NO part of the command ran", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("npm start & npm test")]
    [InlineData("for f in src/TerseSharp.Core/*.cs; do echo \"$f\"; done")]
    [InlineData("for f in a b; do echo $f; done")]
    public void Guard_ForABackgroundOrLoopThatReadsNoDotNetSource_StillAllowsIt(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied, command);

    [Theory]
    [InlineData("for r in /tmp/terse-loop-a; do find \"$r\"; done")]
    [InlineData("for r in /tmp/terse-loop-a; do find $r | wc -l; done")]
    [InlineData("for r in /tmp/terse-loop-a /tmp/terse-loop-b; do find \"$r\" | wc -l; done")]
    [InlineData("for r in /tmp/terse-loop-a /tmp/terse-loop-b; do find $r; done")]
    [InlineData("for f in /tmp/terse-loop-a; do [ -f \"$f\" ] && wc -l \"$f\"; done")]
    public void Guard_ForALoopWhoseEveryWordIsALiteralPathOutsideTheTree_AllowsTheReadItsVariableNames(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("for r in src tests; do find \"$r\"; done")]
    [InlineData("for r in /tmp/terse-loop-a src; do find $r | wc -l; done")]
    [InlineData("for r in $(ls /tmp); do find $r; done")]
    [InlineData("for r in /tmp/terse-loop-a; do read r; cat \"$r\"/notes.md; done")]
    [InlineData("for r in /tmp/terse-loop-a; do r=src; find \"$r\"; done")]
    [InlineData("for r in /tmp/terse-loop-a; do find \"$r\" \"$T\"; done")]
    public void Guard_ForALoopOverAnInTreeWordOrAVariableItCannotBind_StillDeniesTheRead(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied, command);

    [Fact]
    public void Guard_ForADeniedChainCarryingAQuotedHeredoc_ReissuesItsBodyVerbatim()
    {
        const string Commit = "git commit -F - <<'EOF'\nfix: a; b\n; c\nline two; three && four | five\nEOF";

        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git add src/A.cs && " + Commit + "\ngit log --oneline -3\nnpm test" }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Null(verdict.Rewrite);
        Assert.EndsWith("as it stands: git add src/A.cs  |  " + Commit + "  |  npm test", verdict.Routing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git commit -q -F - <<'EOF'\nfix: guard\n\nls -l src/TerseSharp.Server routes to find_files stamps=true\nEOF")]
    [InlineData("git add -u && git commit -q -F - <<'EOF'\nfix: guard\n\nls -l src/TerseSharp.Server routes to find_files stamps=true\nEOF")]
    [InlineData("git add -u\ngit commit -q -F - <<'EOF'\nfix: guard\nls -l src routes to find_files stamps=true\ncat CHANGELOG.md\nEOF")]
    [InlineData("git commit -q -F - <<'EOF'\nfix: guard\n\ncat src/App/OrderService.cs\nEOF")]
    [InlineData("git commit -q -F - <<'EOF'\ngit log --oneline -3\nEOF\nnpm test")]
    public void Guard_ForACommandLineInsideASealedHeredocBody_JudgesItAsTextNotAsACommand(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied, command);

    [Fact]
    public void Guard_ForAHeredocBodyFedToAShell_StillJudgesEveryLineAsACommand() =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "bash <<'EOF'\ncat src/App/OrderService.cs\nEOF" }, Fixtures.RepositoryRoot).Denied);

    [Fact]
    public void Guard_ForARealReadAfterASealedHeredoc_DeniesOnlyThatRead()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git commit -q -F - <<'EOF'\nfix: guard\n\ncat src/App/OrderService.cs\nEOF\ncat README.md" }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.StartsWith("read_text path=\"README.md\"", verdict.Routing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("cd 'PLAIN' && git init -q && git diff -w --numstat")]
    [InlineData("cd 'PLAIN'; git status --porcelain")]
    [InlineData("cd 'PLAIN'; python s.py > dump.txt; wc -l dump.txt")]
    [InlineData("pushd 'PLAIN' && wc -l dump.txt")]
    public void Guard_ForACommandAfterALiteralCdOutOfTheTree_JudgesItInThatDirectory(string template)
    {
        var plain = Directory.CreateTempSubdirectory("terse-guard-cd");

        try
        {
            var command = template.Replace("PLAIN", plain.FullName, StringComparison.Ordinal);
            var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

            Assert.False(verdict.Denied, NotHermetic(plain.FullName, verdict.Reason));
        }
        finally
        {
            plain.Delete(true);
        }
    }

    [Theory]
    [InlineData("cd \"$(mktemp -d)\" && git diff -w --numstat")]
    [InlineData("true && cd 'PLAIN'; wc -l dump.txt")]
    [InlineData("cd 'PLAIN-missing'; wc -l dump.txt")]
    [InlineData("(cd 'PLAIN' && true); git status")]
    [InlineData("cd 'PLAIN' | true; wc -l dump.txt")]
    [InlineData("cd 'PLAIN' & git status")]
    [InlineData("cd 'PLAIN'; cat Foo.cs")]
    public void Guard_ForACdTheGuardCannotFollow_KeepsJudgingTheWorkingDirectory(string template)
    {
        var plain = Directory.CreateTempSubdirectory("terse-guard-cd");

        try
        {
            var command = template.Replace("PLAIN", plain.FullName, StringComparison.Ordinal);

            Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied, command);
        }
        finally
        {
            plain.Delete(true);
        }
    }

    [Theory]
    [InlineData("cd PLAIN || exit 1; tail -5 log.txt")]
    [InlineData("cd PLAIN || exit; cat a.txt")]
    [InlineData("cd PLAIN || exit 1\ncat a.txt")]
    [InlineData("cd PLAIN 2>/dev/null && cat a.txt")]
    [InlineData("cd -- PLAIN && cat a.txt")]
    [InlineData("cd -P PLAIN && wc -l a.txt")]
    [InlineData("cd PLAIN >/dev/null 2>&1; grep -n ERROR log.txt")]
    public void Guard_ForAReadAfterACdThatEitherLandsOutOfTheTreeOrEndsTheShell_JudgesItInThatDirectory(string template)
    {
        var plain = Directory.CreateTempSubdirectory("terse-guard-cd");

        try
        {
            var command = template.Replace("PLAIN", plain.FullName.Replace('\\', '/'), StringComparison.Ordinal);
            var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

            Assert.False(verdict.Denied, NotHermetic(plain.FullName, verdict.Reason));
        }
        finally
        {
            plain.Delete(true);
        }
    }

    [Theory]
    [InlineData("cd src/terse-not-there-yet || exit 1; cat appsettings.json")]
    [InlineData("cd 'PLAIN' || cd src; cat notes.md")]
    [InlineData("cd 'PLAIN' || true; cat notes.md")]
    [InlineData("cd 'PLAIN' | exit; cat notes.md")]
    [InlineData("cd 'PLAIN' || exit 1 | true; cat notes.md")]
    public void Guard_ForACdWhoseFailureDoesNotEndTheShell_KeepsJudgingTheWorkingDirectory(string template)
    {
        var plain = Directory.CreateTempSubdirectory("terse-guard-cd");

        try
        {
            var command = template.Replace("PLAIN", plain.FullName, StringComparison.Ordinal);

            Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied, command);
        }
        finally
        {
            plain.Delete(true);
        }
    }

    [Theory]
    [InlineData("cd 'PLAIN' && ls -la *.log 2>/dev/null | head; head -c 300 37012063.log")]
    [InlineData("cd 'PLAIN' && for f in *.log; do echo \"== $f\"; grep -m3 -iE \"version|cTrader [0-9]\" \"$f\" || true; done")]
    [InlineData("cd 'PLAIN'; grep -c ERROR a.log | sort -rn")]
    public void Guard_ForAPipelineAfterALiteralCdOutOfTheTree_JudgesItInThatDirectory(string template)
    {
        var plain = Directory.CreateTempSubdirectory("terse-guard-cd");

        try
        {
            var command = template.Replace("PLAIN", plain.FullName, StringComparison.Ordinal);
            var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

            Assert.False(verdict.Denied, NotHermetic(plain.FullName, verdict.Reason));
        }
        finally
        {
            plain.Delete(true);
        }
    }

    [Theory]
    [InlineData("awk '/UnhandledException #/{print NR; exit}' OUT/a.log")]
    [InlineData("grep -oE 'ca=.{0,40} [a-z]+|xy' OUT/cb.js | head -2")]
    [InlineData("sed -i \"s/limit: 80/limit: 300/\" OUT/cb.mjs")]
    [InlineData("for v in 5.10.13 5.10.12; do wc -c OUT/r_$v.json; done")]
    public void Guard_ForAQuotedProgramWithSpacesOrALoopWordInsideAnOutOfTreePath_AllowsIt(string template)
    {
        var outside = Directory.CreateTempSubdirectory("terse-guard-out");

        try
        {
            var command = template.Replace("OUT", outside.FullName.Replace('\\', '/'), StringComparison.Ordinal);
            var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

            Assert.False(verdict.Denied, NotHermetic(outside.FullName, verdict.Reason));
        }
        finally
        {
            outside.Delete(true);
        }
    }

    [Theory]
    [InlineData("awk '/UnhandledException #/{print NR; exit}' notes.log", "read_text path=\"notes.log\"")]
    [InlineData("sed -n 's/a b/c d/p' notes.log", "read_text path=\"notes.log\"")]
    [InlineData("grep -nE 'Foo [0-9]+' notes.log", "search_regex query=\"Foo [0-9]+\" glob=\"notes.log\"")]
    public void Guard_ForAQuotedProgramWithSpacesInTheTree_NamesTheFileItReadsNotAFragmentOfTheProgram(string command, string call)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied, command);
        Assert.Equal(call, verdict.Routing);
    }

    [Theory]
    [InlineData("for v in Order Book; do cat src/$v.cs; done")]
    [InlineData("for v in a.txt b.txt; do wc -l src/$v; done")]
    public void Guard_ForALoopWhoseWordsLandInsideTheTree_StillDenies(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied, command);

    [Theory]
    [InlineData("cd src || cd 'OUT'; cat notes.md")]
    [InlineData("for a in 'OUT/' ''; do for b in x.log /tmp/terse-guard-y.log; do cat $a$b; done; done")]
    public void Guard_ForACdOrALoopWordTheShellMayNotTake_KeepsJudgingInTheTree(string template)
    {
        var outside = Directory.CreateTempSubdirectory("terse-guard-or");

        try
        {
            var command = template.Replace("OUT", outside.FullName.Replace('\\', '/'), StringComparison.Ordinal);

            Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied, command);
        }
        finally
        {
            outside.Delete(true);
        }
    }

    [Theory]
    [InlineData("ws.sh")]
    [InlineData("Foo.cs")]
    [InlineData("Foo.csproj")]
    public void Inspect_ForAHeredocWriteToAVariableAssignedOutsideTheTree_AllowsIt(string name)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var scratch = Path.Combine(Path.GetTempPath(), "terse-guard-scratch");
        var command = "S=" + scratch + "; cat > \"$S/" + name + "\" <<'EOF'\necho hi\nEOF";
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("S=SCRATCH; cat src/App/Foo.cs > \"$S/Foo.cs\"")]
    [InlineData("S=src; cat > \"$S/ws.sh\" <<'EOF'\necho hi\nEOF")]
    [InlineData("cat > \"$S/ws.sh\" <<'EOF'\necho hi\nEOF\nS=SCRATCH")]
    public void Inspect_ForAHeredocWriteThatStillLandsInsideTheTreeOrNamesSource_StillDeniesIt(string template)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var scratch = Path.Combine(Path.GetTempPath(), "terse-guard-scratch");
        var command = template.Replace("SCRATCH", scratch, StringComparison.Ordinal);

        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root).Denied, command);
    }

    [Fact]
    public void Reason_ForATextReadOfANonDotNetPathInsideTheTree_SaysJudgedInsideTheTreeNotCSharpSource()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "wc -l dump.txt" }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Contains("judged inside the .NET tree", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("is C#/.NET source", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Reason_ForATextReadNamingDotNetSource_StillCallsItCSharpSource()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "wc -l src/TerseSharp.Core/Result.cs" }, Fixtures.RepositoryRoot);

        Assert.Contains("is C#/.NET source", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git status; npm test ${FLAGS}", "npm test ${FLAGS}")]
    [InlineData("git status; cp $SRC $DST", "cp $SRC $DST")]
    [InlineData("git commit -q -F - <<'EOF'\nsubject; body && more\nEOF\ngit status", "git commit -q -F - <<'EOF'\nsubject; body && more\nEOF")]
    [InlineData("npm pack <<-'END'\n\tdata\n\tEND\ngit status", "npm pack <<-'END'\n\tdata\n\tEND")]
    public void Guard_ForABatchCarryingAPlainVariableOrAQuotedHeredoc_RewritesIt(string command, string rewrite)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied, command);
        Assert.Equal(rewrite, verdict.Rewrite);
    }

    [Theory]
    [InlineData("cd \"$TERSE_GUARD_NO_SUCH_VARIABLE\"; cat notes.md")]
    [InlineData("cd \"$TERSE_GUARD_NO_SUCH_VARIABLE\" && wc -l dump.txt")]
    [InlineData("pushd \"${TERSE_GUARD_NO_SUCH_VARIABLE}\" && tail -3 dump.txt")]
    [InlineData("S=/tmp/terse-guard; cd \"$(cygpath -u \"$S\")\"; cat notes.md")]
    [InlineData("cd \"$(mktemp -d)\" && head -5 notes.md")]
    public void Guard_ForATextReadAfterACdItCannotResolve_AllowsTheRelativeOperandItCannotProveInTree(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("S=src; cd \"$S\"; cat notes.md")]
    [InlineData("S=src; cd \"$S\" && wc -l notes.md")]
    [InlineData("cd src; cat notes.md")]
    [InlineData("cd \"$TERSE_GUARD_NO_SUCH_VARIABLE\"; cat Foo.cs")]
    [InlineData("cd \"$(mktemp -d)\" && cat src/App/OrderService.cs")]
    [InlineData("cd \"$(mktemp -d)\" && cat ROOT/README.md")]
    [InlineData("cd \"$TERSE_GUARD_NO_SUCH_VARIABLE\"; cd ROOT/src; cat notes.md")]
    public void Guard_ForATextReadAfterACdThatResolvesInTheTreeOrThatNamesSource_StillDeniesIt(string template)
    {
        var command = template.Replace("ROOT", Fixtures.RepositoryRoot.Replace('\\', '/'), StringComparison.Ordinal);

        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied, command);
    }

    [Theory]
    [InlineData("git add x && git commit -m y && git log -1", "git add x && git commit -m y")]
    [InlineData("git stash push -u -m \"msg\" -- src/a.cs && git status --short", "git stash push -u -m \"msg\" -- src/a.cs")]
    [InlineData("git fetch && git status --short && git log --oneline -3", "git fetch")]
    [InlineData("git commit -m y && cat README.md", "git commit -m y")]
    [InlineData("git add -- src/a.cs && git commit -m \"x\" && git show --stat --oneline HEAD | tail -20", "git add -- src/a.cs && git commit -m \"x\"")]
    [InlineData("git add a && git commit -m x && git log --oneline -3 | cat", "git add a && git commit -m x")]
    [InlineData("git add a && git commit -m x && cat CHANGELOG.md | head -5", "git add a && git commit -m x")]
    [InlineData("git commit -m y && git diff HEAD~1 | grep -n foo", "git commit -m y")]
    [InlineData("git add x && git log -1 | head -1", "git add x")]
    [InlineData("git add x && git diff --cached | sed -n '1,5p;$p'", "git add x")]
    [InlineData("git add x && git diff --cached | sed -e 's/window/w x/g' | sort -rn", "git add x")]
    [InlineData("git add x && git diff --cached | cut -d / -f 1 | sort -t : -k 2,2n | uniq -c", "git add x")]
    public void Guard_ForAnAndChainWhoseReplacedLinksAreOnlyATrailingRead_RunsTheChainWithoutThem(string command, string rewrite)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Equal(rewrite, verdict.Rewrite);
        Assert.Contains("RAN without its trailing read", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("only if the command succeeded", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("NO part of the command ran", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git add a && git commit -F - <<'EOF'\nfix: a; b\n; c\nline two; three\nEOF\ngit show --stat HEAD | tail -4; git status", "git add a && git commit -F - <<'EOF'\nfix: a; b\n; c\nline two; three\nEOF")]
    [InlineData("git add src/A.cs && git commit -F - <<'EOF'\nfix: a; b\n; c\nline two; three\nEOF\ngit log --oneline -3", "git add src/A.cs && git commit -F - <<'EOF'\nfix: a; b\n; c\nline two; three\nEOF")]
    [InlineData("git add x && git commit -m y; git status --short", "git add x && git commit -m y")]
    [InlineData("git add x && git commit -m y\n\ngit log -1 && git status\n", "git add x && git commit -m y")]
    [InlineData("npm test &&> x.txt; git log --oneline -3", "npm test &&> x.txt")]
    public void Guard_ForReadsAfterAWholeAndChain_RunsTheChainUnchangedAndSaysTheReadsDidNotDependOnIt(string command, string rewrite)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied, command);
        Assert.Equal(rewrite, verdict.Rewrite);
        Assert.Contains("RAN without the reads after it", verdict.Reason, StringComparison.Ordinal);
        Assert.Contains("whether it succeeded or not", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("only if the command succeeded", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("NO part of the command ran", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git add x &&\ngit commit -m y\ngit log -1")]
    [InlineData("git add x && git commit -m y &&\ngit log -1")]
    [InlineData("git add x && git commit -m y; git status; npm test")]
    [InlineData("npm run a; git add x && git commit -m y; git status")]
    [InlineData("git add x && git commit -m y; git diff --cached | tee out.txt")]
    [InlineData("git add x && git commit -m y; cat README.md > copy.md")]
    [InlineData("git add x && git status; git log -1")]
    [InlineData("git add x && git commit -F - <<'EOF'; git log -1\nm\nEOF")]
    [InlineData("git add x && git commit -m y; dotnet build")]
    [InlineData("git add x && sleep 5; git log -1")]
    [InlineData("git add x && git commit -m y & git log -1")]
    public void Guard_ForAnAndChainFollowedByMoreThanPlainReadsOrLeftOpenAtALineEnd_StillDeniesItWhole(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied, command);
        Assert.Null(verdict.Rewrite);
        Assert.Contains("NO part of the command ran", verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ForAnAndChainWithATrailingRead_EmitsTheChainWithoutItAndNamesTheCall()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git add x && git commit -m y && git log -1" }, Fixtures.RepositoryRoot);

        var hook = JsonNode.Parse(ToolGuard.Render(verdict))!["hookSpecificOutput"]!.AsObject();

        Assert.EndsWith("' >&2\ngit add x && git commit -m y", hook["updatedInput"]!["command"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.False(hook.ContainsKey("permissionDecision"));
        Assert.Contains("history maxResults=1", hook["additionalContext"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ForAnAndChainWithAPipedTrailingRead_EmitsTheChainWithoutItAndNamesHistory()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git add x && git commit -m y && git show --stat --oneline HEAD | tail -20" }, Fixtures.RepositoryRoot);

        var hook = JsonNode.Parse(ToolGuard.Render(verdict))!["hookSpecificOutput"]!.AsObject();

        Assert.EndsWith("' >&2\ngit add x && git commit -m y", hook["updatedInput"]!["command"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("history", hook["additionalContext"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git status && git add x")]
    [InlineData("git add x && git status --short && git commit -m y")]
    [InlineData("git add x && dotnet build")]
    [InlineData("git add x && sleep 5 && git log -1")]
    [InlineData("echo hi && git log --oneline -3")]
    public void Guard_ForAnAndChainWhoseReplacedLinkIsNotOnlyATrailingRead_StillDeniesItWhole(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Null(verdict.Rewrite);
        Assert.Contains("NO part of the command ran", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git add x && git diff --cached --output=staged.patch")]
    [InlineData("git commit -m y && git log -1 --output=last.txt")]
    [InlineData("git add a && git commit -m x && git show --stat HEAD | tee out.txt")]
    [InlineData("git add a && git commit -m x && git show --stat HEAD | tail -20 > out.txt")]
    [InlineData("git add a && git commit -m x && git log -1 | sh")]
    [InlineData("git add a && git commit -m x && git log -1 | git apply")]
    [InlineData("git add a && git diff --cached | sort -o snap.txt")]
    [InlineData("git add a && git diff --cached | sort -ro snap.txt")]
    [InlineData("git add a && git diff --cached | sort notes.txt")]
    [InlineData("git add a && git diff --cached | uniq - out.txt")]
    [InlineData("git add a && git diff --cached | iconv -f utf8 --output=out.txt")]
    [InlineData("git add a && git diff --cached | sed -n 'w out.txt'")]
    [InlineData("git add a && git diff --cached | sed 's/a/b/w out.txt'")]
    [InlineData("git add a && git diff --cached | sed -i s/a/b/ notes.txt")]
    [InlineData("git add a && git diff --cached | dos2unix -n in.txt out.txt")]
    public void Guard_ForAnAndChainEndingInAGitReadThatWritesAFile_IsNeverRewrittenAsATrailingRead(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.Null(verdict.Rewrite);
        Assert.DoesNotContain("RAN without its trailing read", verdict.Reason ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ls \"$TERSE_GUARD_OUTSIDE_PROBE/Spotware/Logs\"")]
    [InlineData("ls -la $TERSE_GUARD_OUTSIDE_PROBE/Temp")]
    [InlineData("tail -5 \"${TERSE_GUARD_OUTSIDE_PROBE}\\Spotware\\Logs\\a.log\"")]
    public void Inspect_ForAPathUnderAnEnvironmentVariableOutsideTheTree_AllowsTheTextRead(string command)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;

        Environment.SetEnvironmentVariable("TERSE_GUARD_OUTSIDE_PROBE", Path.Combine(Path.GetTempPath(), "terse-guard-environment"));

        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.False(verdict.Denied, verdict.Reason);
        Assert.StartsWith("no-tool ", verdict.Allowance, StringComparison.Ordinal);
    }
    [Theory]
    [InlineData("ls \"$TERSE_GUARD_UNSET_PROBE/notes.md\"")]
    [InlineData("ls '$TERSE_GUARD_OUTSIDE_PROBE/notes.md'")]
    [InlineData("ls \"$TERSE_GUARD_OUTSIDE_PROBE/notes.md\"; TERSE_GUARD_OUTSIDE_PROBE=src")]
    [InlineData("TERSE_GUARD_OUTSIDE_PROBE=src; ls \"$TERSE_GUARD_OUTSIDE_PROBE/notes.md\"")]
    [InlineData("cat \"$TERSE_GUARD_INSIDE_PROBE/notes.md\"")]
    public void Inspect_ForAnEnvironmentVariableThatDoesNotSoundlyExpandOutsideTheTree_StillDeniesTheRead(string command)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;

        Environment.SetEnvironmentVariable("TERSE_GUARD_OUTSIDE_PROBE", Path.Combine(Path.GetTempPath(), "terse-guard-environment"));
        Environment.SetEnvironmentVariable("TERSE_GUARD_INSIDE_PROBE", root);

        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root).Denied, command);
    }

    [Fact]
    public void Inspect_ForAVariableTheShellManagesItself_NeverExpandsItFromTheHooksEnvironment()
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var previous = Environment.GetEnvironmentVariable("PWD");

        Environment.SetEnvironmentVariable("PWD", Path.Combine(Path.GetTempPath(), "terse-guard-environment"));

        try
        {
            Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "cat \"$PWD/notes.md\"" }, root).Denied);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PWD", previous);
        }
    }

    [Fact]
    public void Inspect_ForAByteCountOfAnInTreeFile_RoutesToTheFileListingInsteadOfReadingItWhole()
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "wc -c dev-cid.user" }, root);

        Assert.True(verdict.Denied);
        Assert.Contains("find_files glob=\"dev-cid.user\" stamps=true", verdict.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("read_text", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("git log -1 --stat", "history commit=HEAD")]
    [InlineData("git log --oneline -1 --stat HEAD~2", "history commit=HEAD~2")]
    [InlineData("git log -n1 --stat 1a2b3c4d", "history commit=1a2b3c4d")]
    public void Inspect_ForAOneCommitLogStat_DeniesItAndRoutesToHistoryCommit(string command, string call)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.True(verdict.Denied, command);
        Assert.Equal(call, verdict.Routing);
    }

    [Theory]
    [InlineData("git log --oneline -3 --stat")]
    [InlineData("git log -1 --stat -- README.md")]
    [InlineData("git log -3 --format='%h %(trailers:key=Co-Authored-By)'")]
    public void Inspect_ForALogShapeHistoryCannotAnswerInOneCall_StillAllowsIt(string command)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;

        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root).Denied, command);
    }

    [Fact]
    public void Guard_ForAnAndChainEndingInATreeThatWritesAFile_IsNeverRewrittenAsATrailingRead()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git add x && tree -o listing.txt" }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Null(verdict.Rewrite);
    }

    [Fact]
    public void Guard_ForAnAndChainEndingInAPlainTree_StillRunsWithoutIt() =>
        Assert.Equal("git add x", ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git add x && tree src" }, Fixtures.RepositoryRoot).Rewrite);

    [Theory]
    [InlineData("git diff --output=x.patch")]
    [InlineData("git diff --output x.patch HEAD~1")]
    [InlineData("git show --output=show.txt HEAD")]
    public void Inspect_ForAGitReadWritingItsOutputOptionToAFileOutsideTheSource_AllowsIt(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied);

    [Theory]
    [InlineData("git diff --output=src/TerseSharp.Core/Leak.cs")]
    [InlineData("git diff")]
    public void Inspect_ForAGitReadWritingItsOutputOptionIntoTheSource_StillDeniesIt(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied);

    [Theory]
    [InlineData("ls \"$(dirname \"$(which claude)\")\"")]
    [InlineData("wc -c \"$(mktemp)\"")]
    [InlineData("ls -la \"$(dirname \"$(which dotnet)\")\" 2>/dev/null")]
    public void Inspect_ForAMetadataReadOfAnOperandOnlyTheShellCanExpand_AllowsIt(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied);

    [Theory]
    [InlineData("cat \"$TERSE_GUARD_UNSET_PROBE/notes.md\"")]
    [InlineData("wc -l \"$TERSE_GUARD_UNSET_PROBE/notes.md\"")]
    [InlineData("wc -c \"$TERSE_GUARD_UNSET_PROBE/OrderService.cs\"")]
    [InlineData("ls \"$TERSE_GUARD_UNSET_PROBE\" src")]
    [InlineData("ls \"$(pwd)/src\"")]
    public void Inspect_ForAnUnexpandedOperandThatIsNoMetadataReadOrBesideAPlainOne_StillDeniesIt(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied);

    [Theory]
    [InlineData("perl -pi -e 's/a/b/' src/TerseSharp.Core/OutlineService.cs")]
    [InlineData("perl -0777 -pi -e 's/a/b/g' src/TerseSharp.Core/OutlineService.cs")]
    [InlineData("perl -i.bak -pe 's/a/b/' src/TerseSharp.Core/OutlineService.cs")]
    [InlineData("echo x | tee src/TerseSharp.Core/OutlineService.cs")]
    [InlineData("python -c \"p='src/TerseSharp.Core/OutlineService.cs'; open(p,'w').write('x')\"")]
    [InlineData("python3 -c \"open('src/TerseSharp.Core/OutlineService.cs','w')\"")]
    [InlineData("py -c \"open('src/TerseSharp.Core/OutlineService.cs','w')\"")]
    [InlineData("python -c \"import shutil; shutil.copy('/tmp/x','src/TerseSharp.Core/OutlineService.cs')\"")]
    [InlineData("node -e \"require('fs').writeFileSync('src/TerseSharp.Core/OutlineService.cs','x')\"")]
    public void Inspect_ForAShellEditOfInTreeDotNetSource_DeniesItAndRoutesToAWriteTool(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Matches("^(edit_text|write_text) path=\"src/TerseSharp.Core/OutlineService.cs\"", verdict.Routing);
    }

    [Fact]
    public void Inspect_ForAnInPlaceSedOfACSharpFile_RoutesToEditTextNotARead()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "sed -i 's/a/b/' src/TerseSharp.Core/OutlineService.cs" }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.StartsWith("edit_text path=\"src/TerseSharp.Core/OutlineService.cs\" force=true edits=", verdict.Routing, StringComparison.Ordinal);
        Assert.DoesNotContain("get_file_outline", verdict.Routing, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_ForATeeThatOverwritesInTreeSource_RoutesToWriteText() =>
        Assert.StartsWith(
            "write_text path=\"src/TerseSharp.Core/OutlineService.cs\" force=true",
            ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "echo x | tee src/TerseSharp.Core/OutlineService.cs" }, Fixtures.RepositoryRoot).Routing,
            StringComparison.Ordinal);

    [Theory]
    [InlineData("python scripts/report.py")]
    [InlineData("python -c \"print(1)\"")]
    [InlineData("echo x | tee notes.txt")]
    [InlineData("perl -ne 'print if /a/' notes.txt")]
    public void Inspect_ForAShellCommandThatEditsNoInTreeDotNetSource_StillAllowsIt(string command) =>
        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied);

    [Fact]
    public void Inspect_ForATeeIntoADotNetFileOutsideTheTree_AllowsIt()
    {
        var outside = Path.Combine(Path.GetTempPath(), "terse-guard-tee-" + Guid.NewGuid().ToString("N") + ".cs").Replace('\\', '/');

        Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "echo x | tee " + outside }, Fixtures.RepositoryRoot).Denied);
    }

    [Fact]
    public void Guard_ForAHeredocWriteAfterALiteralCdOutOfTheTree_JudgesTheRedirectThereAndAllowsIt()
    {
        var plain = Directory.CreateTempSubdirectory("terse-guard-cd");

        try
        {
            var command = "cd " + plain.FullName.Replace('\\', '/') + " && cat > x.py <<'EOF'\nimport os\nfor n in range(3): print(n)\nEOF\npython x.py";

            Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied);
        }
        finally
        {
            plain.Delete(true);
        }
    }

    [Fact]
    public void Guard_ForAHeredocWriteAfterALiteralCdIntoTheTree_RoutesToWriteTextWithTheCdResolvedPath()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "cd src && cat > notes.txt <<'EOF'\nbody line\nEOF\nnpm test" }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.StartsWith("write_text path=\"src/notes.txt\"", verdict.Routing, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_ForADeniedCompoundCarryingAHeredoc_ListsItsBodyWithTheSegmentThatOpenedIt()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "git add x && python3 - <<'EOF'\nimport os\nfor n in range(3): print(n)\nEOF\ncat src/App/OrderService.cs\nnpm test" }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Contains("python3 - <<'EOF'\nimport os\nfor n in range(3): print(n)\nEOF", verdict.Routing, StringComparison.Ordinal);
        Assert.DoesNotContain("  |  import os", verdict.Routing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("python3 -c \"print(open('src/TerseSharp.Core/OutlineService.cs').read()[:200])\"")]
    [InlineData("python3 -c \"print(open('src/TerseSharp.Core/AtomicWrite.cs').read())\"")]
    [InlineData("python3 -c \"import sys; sys.stdout.write(open('src/TerseSharp.Core/OutlineService.cs').read().split('a')[0])\"")]
    [InlineData("node -e \"console.log(require('fs').readFileSync('src/TerseSharp.Core/OutlineService.cs','utf8'))\"")]
    public void Inspect_ForAScriptThatOnlyReadsInTreeSource_IsNeverRoutedToAWriteTool(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.DoesNotContain("EDITS", verdict.Reason ?? string.Empty, StringComparison.Ordinal);
        Assert.False(verdict.Routing?.StartsWith("edit_text", StringComparison.Ordinal) ?? false);
        Assert.False(verdict.Routing?.StartsWith("write_text", StringComparison.Ordinal) ?? false);
    }

    [Fact]
    public void Inspect_ForAnInPlaceSedWithABackupSuffix_RoutesToEditTextNotARead() =>
        Assert.StartsWith(
            "edit_text path=\"src/TerseSharp.Core/OutlineService.cs\"",
            ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "sed --in-place=.bak 's/a/b/' src/TerseSharp.Core/OutlineService.cs" }, Fixtures.RepositoryRoot).Routing,
            StringComparison.Ordinal);

    [Theory]
    [InlineData("python -c \"f=open('src/TerseSharp.Core/OutlineService.cs','w+'); f.close()\"")]
    [InlineData("python -c \"print('x', file=open('src/TerseSharp.Core/OutlineService.cs','wt'))\"")]
    [InlineData("python -c \"open('src/TerseSharp.Core/OutlineService.cs','r+').close()\"")]
    [InlineData("python -c \"open('src/TerseSharp.Core/OutlineService.cs','x')\"")]
    [InlineData("python -c \"open('src/TerseSharp.Core/OutlineService.cs', encoding='utf8', mode='a')\"")]
    [InlineData("python -c \"from pathlib import Path; Path('src/TerseSharp.Core/OutlineService.cs').open('w')\"")]
    [InlineData("python -c \"from pathlib import Path; Path('src/TerseSharp.Core/OutlineService.cs').replace('/tmp/x.txt')\"")]
    [InlineData("python -c \"import shutil; shutil.move('src/TerseSharp.Core/OutlineService.cs','/tmp/x.txt')\"")]
    [InlineData("node -e \"require('fs').renameSync('src/TerseSharp.Core/OutlineService.cs','/tmp/x.txt')\"")]
    [InlineData("node -e \"require('fs').createWriteStream('src/TerseSharp.Core/OutlineService.cs').end('x')\"")]
    [InlineData("node -e \"require('fs').rmSync('src/TerseSharp.Core/OutlineService.cs')\"")]
    [InlineData("node -e \"require('fs').unlinkSync('src/TerseSharp.Core/OutlineService.cs')\"")]
    [InlineData("node -e \"require('fs').openSync('src/TerseSharp.Core/OutlineService.cs','w')\"")]
    [InlineData("node -e \"require('fs').promises.rm('src/TerseSharp.Core/OutlineService.cs')\"")]
    public void Inspect_ForAScriptWriteByOpenModeOrAWriteCall_DeniesItAndRoutesToAWriteTool(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Matches("^(edit_text|write_text) path=\"src/TerseSharp.Core/OutlineService.cs\"", verdict.Routing);
    }

    [Theory]
    [InlineData("python3 -c \"print(open('src/TerseSharp.Core/OutlineService.cs').read().replace('b','a'))\"")]
    [InlineData("python3 -c \"import shutil; print(shutil.which('dotnet'), open('src/TerseSharp.Core/OutlineService.cs').read())\"")]
    [InlineData("python3 -c \"print(open('src/TerseSharp.Core/OutlineService.cs', 'r', encoding='utf8').read())\"")]
    [InlineData("python3 -c \"print(open('src/TerseSharp.Core/OutlineService.cs','rb').read()[:9])\"")]
    [InlineData("python3 -c \"import datetime; print(datetime.date.today().replace(year=2020), open('src/TerseSharp.Core/OutlineService.cs').read())\"")]
    [InlineData("python3 -c \"from pathlib import Path; print(Path('src/TerseSharp.Core/OutlineService.cs').open().read())\"")]
    [InlineData("node -e \"console.log(require('fs').readFileSync('src/TerseSharp.Core/OutlineService.cs','utf8').replace('a','b'))\"")]
    [InlineData("node -e \"const fd=require('fs').openSync('src/TerseSharp.Core/OutlineService.cs','r'); console.log(fd)\"")]
    public void Inspect_ForAScriptThatReadsWithAModeOrAStringReplace_IsNeverRoutedToAWriteTool(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.DoesNotContain("EDITS", verdict.Reason ?? string.Empty, StringComparison.Ordinal);
        Assert.False(verdict.Routing?.StartsWith("edit_text", StringComparison.Ordinal) ?? false);
        Assert.False(verdict.Routing?.StartsWith("write_text", StringComparison.Ordinal) ?? false);
    }

    [Fact]
    public async Task Inspect_ForAReadAfterACdIntoAnotherDotNetTreeThroughAnAssignedVariable_NamesTheResolvedPathInsteadOfCallingItUnassigned()
    {
        var scratch = Directory.CreateTempSubdirectory("terse-guard-warm");

        try
        {
            var warm = scratch.CreateSubdirectory("warm");
            await File.WriteAllTextAsync(Path.Combine(warm.FullName, "Warm.csproj"), "<Project />", TestContext.Current.CancellationToken);
            var literal = scratch.FullName.Replace('\\', '/');
            var entered = "S=\"SCRATCH\"; cd \"$S/warm\" && cat \"$S/warm/out.txt\"".Replace("SCRATCH", literal, StringComparison.Ordinal);
            var stayed = "S=\"SCRATCH\"; cat \"$S/warm/out.txt\"".Replace("SCRATCH", literal, StringComparison.Ordinal);

            var denied = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = entered }, Fixtures.RepositoryRoot);

            Assert.True(denied.Denied, entered);
            Assert.DoesNotContain(ToolGuard.UnassignedMarker, denied.Reason, StringComparison.Ordinal);
            Assert.DoesNotContain("$S/", denied.Routing!.Split("  |  ")[0], StringComparison.Ordinal);
            Assert.False(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = stayed }, Fixtures.RepositoryRoot).Denied, stayed);
        }
        finally
        {
            scratch.Delete(true);
        }
    }

    [Theory]
    [InlineData("find \"SCRATCH\" -name \"*.trx\"")]
    [InlineData("find \"SCRATCH\" -iname \"*.log\" | head")]
    [InlineData("find \"SCRATCH\" -path \"*/ci/*.trx\"")]
    [InlineData("find \"/c/terse-guard-scratch/ci/mac\" -name \"*.trx\"")]
    [InlineData("S=\"SCRATCH\"; find \"$S\" -name \"*.trx\" | head")]
    public void Inspect_ForAFindOutsideTheTreeWhosePatternLooksLikeAFile_AllowsItBecauseThePatternIsNotAPath(string template)
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        var scratch = Path.Combine(Path.GetTempPath(), "terse-guard-scratch").Replace('\\', '/');
        var command = template.Replace("SCRATCH", scratch, StringComparison.Ordinal);
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("find \"SCRATCH\" -name \"*.cs\"")]
    [InlineData("find src -name \"*.trx\"")]
    [InlineData("find \"SCRATCH\" -iname \"*.log\" -newer src/notes.md")]
    [InlineData("find -name \"*.trx\"")]
    public void Inspect_ForAFindWhoseRootOrComparedFileIsInTheTreeOrWhosePatternNamesSource_StillDeniesIt(string template)
    {
        var scratch = Path.Combine(Path.GetTempPath(), "terse-guard-scratch").Replace('\\', '/');
        var command = template.Replace("SCRATCH", scratch, StringComparison.Ordinal);

        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied, command);
    }

    [Fact]
    public void Inspect_ForALoopOverAPathAnExportedVariableHoldsOutsideTheTree_AllowsTheReadLikeItsLiteralSpelling()
    {
        var root = Path.GetDirectoryName(typeof(ToolGuardTests).Assembly.Location)!;
        Environment.SetEnvironmentVariable("TERSE_GUARD_LOOP_SCRATCH", Path.Combine(Path.GetTempPath(), "terse-guard-scratch"));

        try
        {
            var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "for f in \"$TERSE_GUARD_LOOP_SCRATCH/ci-ubuntu.log\"; do grep -n FAIL \"$f\"; done" }, root);

            Assert.False(verdict.Denied, verdict.Reason);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TERSE_GUARD_LOOP_SCRATCH", null);
        }
    }

    [Theory]
    [InlineData("for f in \"$TERSE_GUARD_LOOP_SCRATCH2/OrderService.cs\"; do cat \"$f\"; done")]
    [InlineData("TERSE_GUARD_LOOP_SCRATCH2=src; for f in \"$TERSE_GUARD_LOOP_SCRATCH2/notes.md\"; do cat \"$f\"; done")]
    [InlineData("for f in \"$TERSE_GUARD_LOOP_SCRATCH2/notes.md\" src/notes.md; do cat \"$f\"; done")]
    [InlineData("read TERSE_GUARD_LOOP_SCRATCH2 <<< src; for f in \"$TERSE_GUARD_LOOP_SCRATCH2/notes.md\"; do cat \"$f\"; done")]
    [InlineData("printf -v TERSE_GUARD_LOOP_SCRATCH2 %s src; for f in \"$TERSE_GUARD_LOOP_SCRATCH2/notes.md\"; do cat \"$f\"; done")]
    [InlineData("TERSE_GUARD_LOOP_SCRATCH2+=/../src; for f in \"$TERSE_GUARD_LOOP_SCRATCH2/notes.md\"; do cat \"$f\"; done")]
    public void Inspect_ForALoopOverAnExportedVariableThatNamesSourceIsReassignedOrAlsoWalksTheTree_StillDeniesIt(string command)
    {
        Environment.SetEnvironmentVariable("TERSE_GUARD_LOOP_SCRATCH2", Path.Combine(Path.GetTempPath(), "terse-guard-scratch"));

        try
        {
            Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied, command);
        }
        finally
        {
            Environment.SetEnvironmentVariable("TERSE_GUARD_LOOP_SCRATCH2", null);
        }
    }

    [Theory]
    [InlineData("for f in \"SCRATCH/notes.md\" src/notes.md; do cat \"$f\"; done")]
    [InlineData("for f in SCRATCH/a.log src/OrderService.cs; do grep -n x \"$f\"; done")]
    [InlineData("for x in a; do echo \"$x\"; done; for f in SCRATCH/notes.md README.md; do cat \"$f\"; done")]
    public void Inspect_ForALoopWhoseLaterWordNamesTheTree_DeniesItThoughItsFirstWordIsOutside(string template)
    {
        var command = template.Replace("SCRATCH", Path.Combine(Path.GetTempPath(), "terse-guard-scratch").Replace('\\', '/'), StringComparison.Ordinal);

        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied, command);
    }

    [Fact]
    public void Render_ForADenial_NamesTheToolSearchLoadOfEveryToolItRoutesTo()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "dotnet build && cat src/OrderService.cs" }, Fixtures.RepositoryRoot);

        var context = JsonNode.Parse(ToolGuard.Render(verdict))!["hookSpecificOutput"]!["additionalContext"]!.GetValue<string>();

        Assert.EndsWith("ToolSearch select:mcp__" + ClientRegistrar.ServerName + "__build,mcp__" + ClientRegistrar.ServerName + "__get_file_outline", context, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ForARoutingThatQuotesTheWordThen_LoadsOnlyTheToolItCalls()
    {
        var verdict = ToolGuard.Inspect("Grep", new JsonObject { ["pattern"] = "if x then cat", ["glob"] = "*.cs" });

        var context = JsonNode.Parse(ToolGuard.Render(verdict))!["hookSpecificOutput"]!["additionalContext"]!.GetValue<string>();

        Assert.EndsWith("ToolSearch select:mcp__terse-sharp__search_text", context, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_ForADenialWithAReissuedRemainder_LoadsNoToolFromTheShellText()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "dotnet build; echo then cat" }, Fixtures.RepositoryRoot);

        var context = JsonNode.Parse(ToolGuard.Render(verdict))!["hookSpecificOutput"]!["additionalContext"]!.GetValue<string>();

        Assert.EndsWith("ToolSearch select:mcp__terse-sharp__build", context, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_ForADeniedChainAfterAnAssignment_ReissuesTheRemainderAsTheCommandSpelledIt()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "X=1; dotnet build; echo $X" }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.EndsWith("as it stands: X=1  |  echo $X", verdict.Routing, StringComparison.Ordinal);
    }

    [Fact]
    public void Guard_ForADeniedSegmentInsideALoop_ReissuesNoFragmentOfTheLoop()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "for r in /tmp/terse-loop-a /tmp/terse-loop-b; do dotnet build; done" }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.Equal("build", verdict.Routing);
    }

    [Fact]
    public void Guard_ForAnAllowedLoopBesideADeniedSegment_ReissuesTheWholeLoopAsOneSegment()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "dotnet build; for f in a b; do echo $f; done" }, Fixtures.RepositoryRoot);

        Assert.True(verdict.Denied);
        Assert.EndsWith("as it stands: for f in a b; do echo $f; done", verdict.Routing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("for r in /tmp/terse-loop-a; do printf -vr src; find \"$r\"; done")]
    [InlineData("for r in /tmp/terse-loop-a; do . /tmp/terse-set.sh; find \"$r\"; done")]
    [InlineData("for r in /tmp/terse-loop-a; do source /tmp/terse-set.sh; find \"$r\"; done")]
    [InlineData("for r in /tmp/terse-loop-a; do read -ar < /tmp/terse-list; find \"$r\"; done")]
    [InlineData("for f in /tmp/terse-loop-a; do printf -vf .; cat \"$f\"/README.md; done")]
    public void Guard_ForALoopThatRebindsItsVariableThroughAnAttachedFlagOrASourcedFile_StillDeniesTheRead(string command) =>
        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied, command);

    [Theory]
    [InlineData("for r in /tmp/terse-loop-a; do printf -v other x; find \"$r\"; done")]
    [InlineData("for r in /tmp/terse-loop-a; do echo -v; find \"$r\" | wc -l; done")]
    public void Guard_ForALoopWhoseVariableNoFlagOrSourcedFileRebinds_StillAllowsTheRead(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("cat {0}/{{terse-x,{1}/README.md}}")]
    [InlineData("head -n 3 {0}/{{terse-x,{1}/README.md}}")]
    [InlineData("for f in /tmp/terse-loop-a; do cat {0}/{{terse-x,{1}/README.md}}; done")]
    [InlineData("cat {{{0}/terse-x.txt,{0}/{1}/README.md}}")]
    [InlineData("cat {{/tmp/terse-x,README.md}}")]
    public void Guard_ForABraceListOneOfWhoseAlternativesLandsInTheTree_DeniesTheRead(string shape)
    {
        var root = Path.TrimEndingDirectorySeparator(Fixtures.RepositoryRoot);
        var command = string.Format(CultureInfo.InvariantCulture, shape, Path.GetDirectoryName(root)!.Replace('\\', '/'), Path.GetFileName(root));

        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied, command);
    }

    [Theory]
    [InlineData("cat {0}/{{terse-x,terse-y}}")]
    [InlineData("cat /tmp/{{terse-a,terse-b}}")]
    public void Guard_ForABraceListWhoseEveryAlternativeLiesOutsideTheTree_AllowsTheRead(string shape)
    {
        var root = Path.TrimEndingDirectorySeparator(Fixtures.RepositoryRoot);
        var command = string.Format(CultureInfo.InvariantCulture, shape, Path.GetDirectoryName(root)!.Replace('\\', '/'));
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("cat /tmp/..{0}/README.md")]
    [InlineData("cat /tmp/{{terse-x,..{0}/README.md}}")]
    public void Guard_ForAPosixPathThatClimbsOutOfTmpBackIntoTheTree_JudgesItInsideTheTree(string shape)
    {
        var root = Path.TrimEndingDirectorySeparator(Fixtures.RepositoryRoot);
        var posix = OperatingSystem.IsWindows() ? "/" + char.ToLowerInvariant(root[0]) + root[2..].Replace('\\', '/') : root;
        var command = string.Format(CultureInfo.InvariantCulture, shape, posix);

        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied, command);
    }

    [Fact]
    public void Inspect_ForALoopTooLongToJudgeWordByWord_StillJudgesEveryWordOnItsOwn()
    {
        var scratch = Path.Combine(Path.GetTempPath(), "terse-guard-scratch").Replace('\\', '/');
        var words = string.Join(' ', Enumerable.Range(0, 70).Select(index => string.Create(CultureInfo.InvariantCulture, $"{scratch}/a{index}.log")));
        var command = "for f in " + words + " README.md; do cat \"$f\"; done";

        Assert.True(ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, Fixtures.RepositoryRoot).Denied, command);
    }

    [Theory]
    [InlineData("ls -l --time-style=+%H:%M:%S bin/Debug/Views.dll src/Views/GdiHost.cs")]
    [InlineData("ls -la src/Views/GdiHost.cs")]
    [InlineData("ls --full-time src/Views")]
    public void Inspect_ForALongListing_RoutesToFindFilesWithStampsNotToAnOutline(string command)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command });

        Assert.True(verdict.Denied);
        Assert.Contains("find_files", verdict.Routing, StringComparison.Ordinal);
        Assert.Contains("stamps=true", verdict.Routing, StringComparison.Ordinal);
        Assert.DoesNotContain("get_file_outline", verdict.Routing, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_ForAPlainListingOfASourceFile_StillRoutesToItsOutline()
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "ls src/Views/GdiHost.cs" });

        Assert.Contains("get_file_outline", verdict.Routing, StringComparison.Ordinal);
    }

    [Fact]
    public void Inspect_ForACompoundCommand_LeavesTheWeeklyTelemetryOutOfTheDenial()
    {
        var single = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "cat src/Views/GdiHost.cs" });
        var compound = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = "cat src/Views/GdiHost.cs && grep -n Dpi src/Views/Chart.cs" });

        Assert.True(single.Denied);
        Assert.DoesNotContain("Measured over one week", single.Reason, StringComparison.Ordinal);
        Assert.True(compound.Denied);
        Assert.DoesNotContain("Measured over one week", compound.Reason, StringComparison.Ordinal);
    }
}

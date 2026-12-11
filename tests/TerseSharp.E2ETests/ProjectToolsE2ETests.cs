namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class ProjectToolsE2ETests(TerseServerFixture server)
{
    private const string Project = "src/Fixture.Trading/Fixture.Trading.csproj";

    [Fact]
    public async Task SolutionProjects_ReadsTheSlnxItself()
    {
        var text = await server.CallAsync("solution_projects", []);

        Assert.Contains("Fixture.Trading.csproj", text, StringComparison.Ordinal);
        Assert.Contains("1 projects", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SolutionAddProject_WithDryRun_ShowsTheAddedEntry()
    {
        var text = await server.CallAsync("solution_add_project", new()
        {
            ["project"] = "src/Fixture.Extra/Fixture.Extra.csproj",
            ["dryRun"] = true,
        });

        Assert.Contains("Fixture.Extra", text, StringComparison.Ordinal);
        Assert.Contains("dryRun", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SolutionAddProject_ForAProjectAlreadyPresent_IsRefused()
    {
        var text = await server.CallAsync("solution_add_project", new() { ["project"] = Project, ["dryRun"] = true });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("already in the solution", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SolutionRemoveProject_WithDryRun_ShowsTheRemoval()
    {
        var text = await server.CallAsync("solution_remove_project", new() { ["project"] = Project, ["dryRun"] = true });

        Assert.Contains("dryRun", text, StringComparison.Ordinal);
        Assert.Contains("-", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProjectCreate_WithDryRun_ProducesAnSdkStyleProject()
    {
        var text = await server.CallAsync("project_create", new()
        {
            ["project"] = "src/Fixture.New/Fixture.New.csproj",
            ["kind"] = "console",
            ["dryRun"] = true,
        });

        Assert.Contains("Microsoft.NET.Sdk", text, StringComparison.Ordinal);
        Assert.Contains("OutputType", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProjectCreate_ForAnExistingProject_IsRefused()
    {
        var text = await server.CallAsync("project_create", new() { ["project"] = Project, ["dryRun"] = true });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("already exists", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProjectProperties_ReadsTheDeclaredProperties()
    {
        var text = await server.CallAsync("project_properties", new() { ["project"] = Project });

        Assert.Contains(" properties", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProjectSetProperty_WithDryRun_ShowsTheNewProperty()
    {
        var text = await server.CallAsync("project_set_property", new()
        {
            ["project"] = Project,
            ["name"] = "LangVersion",
            ["value"] = "preview",
            ["dryRun"] = true,
        });

        Assert.Contains("LangVersion", text, StringComparison.Ordinal);
        Assert.Contains("preview", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProjectSetProperty_WithDryRun_HeadsTheDiffWithTheWorkspaceRelativePath()
    {
        var text = await server.CallAsync("project_set_property", new()
        {
            ["project"] = Project,
            ["name"] = "Description",
            ["value"] = "x",
            ["dryRun"] = true,
        });

        var relative = Project.Replace('/', Path.DirectorySeparatorChar);

        Assert.Contains("--- " + relative, text, StringComparison.Ordinal);
        Assert.Contains("+++ " + relative, text, StringComparison.Ordinal);
        Assert.DoesNotContain(TerseServerFixture.FixtureRoot, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PackageList_ReportsReferences()
    {
        var text = await server.CallAsync("package_list", new() { ["project"] = Project });

        Assert.Contains("references", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PackageAdd_WhenCentralPackageManagementSitsAboveTheWorkspace_IsRefused()
    {
        var text = await server.CallAsync("package_add", new()
        {
            ["project"] = Project,
            ["package"] = "Serilog",
            ["version"] = "4.0.0",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("above the workspace root", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PackageRemove_ForAPackageThatIsNotThere_IsRefused()
    {
        var text = await server.CallAsync("package_remove", new()
        {
            ["project"] = Project,
            ["package"] = "NotReferenced",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProjectAddReference_WithDryRun_AddsAProjectReference()
    {
        var text = await server.CallAsync("project_add_reference", new()
        {
            ["project"] = Project,
            ["target"] = "src/Fixture.Other/Fixture.Other.csproj",
            ["dryRun"] = true,
        });

        Assert.Contains("Fixture.Other", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProjectRemoveReference_ForAMissingReference_IsRefused()
    {
        var text = await server.CallAsync("project_remove_reference", new()
        {
            ["project"] = Project,
            ["target"] = "src/Fixture.Absent/Fixture.Absent.csproj",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SolutionProjects_WithAPathToAnUnloadedSolution_AnswersFromTheFileWithoutLoadingIt()
    {
        var unloaded = Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "BrokenSolution", "BrokenSolution.slnx");

        var text = await server.CallAsync("solution_projects", new() { ["path"] = unloaded });
        var loaded = await server.CallAsync("list_workspaces", []);

        Assert.Contains("Fixture.Broken", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Fixture.Trading", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.DoesNotContain("BrokenSolution", loaded, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SolutionProjects_WithAPathThatIsNotASolutionFile_IsRefusedWithARemedy()
    {
        var text = await server.CallAsync("solution_projects", new() { ["path"] = "appsettings.json" });

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
        Assert.Contains(".slnx", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SolutionProjects_WithASolutionFilterThatDoesNotExist_SaysSoRatherThanAnsweringZeroProjects()
    {
        var text = await server.CallAsync("solution_projects", new() { ["path"] = "Filtered.slnf" });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("does not exist", text, StringComparison.Ordinal);
        Assert.DoesNotContain("0 projects", text, StringComparison.Ordinal);
        Assert.DoesNotContain("read  ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SolutionProjects_WithAPathThatDoesNotExist_SaysSoInsteadOfAnsweringZero()
    {
        var text = await server.CallAsync("solution_projects", new() { ["path"] = "NoSuchSolution.slnx" });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("does not exist", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("find_files", text, StringComparison.Ordinal);
        Assert.DoesNotContain("loaded workspace", text, StringComparison.Ordinal);
        Assert.DoesNotContain("0 projects", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SolutionProjects_WithAPath_NamesTheFileItReadWithoutClaimingItIsOutsideTheWorkspace()
    {
        var outside = Path.Combine(TerseServerFixture.RepositoryRoot, "fixtures", "BrokenSolution", "BrokenSolution.slnx");
        var inside = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx");

        var byOutsidePath = await server.CallAsync("solution_projects", new() { ["path"] = outside });
        var byInsidePath = await server.CallAsync("solution_projects", new() { ["path"] = inside });
        var byWorkspace = await server.CallAsync("solution_projects", []);

        Assert.Contains("read  " + outside, byOutsidePath, StringComparison.Ordinal);
        Assert.Contains("read  " + inside, byInsidePath, StringComparison.Ordinal);
        Assert.DoesNotContain("outside-workspace", byInsidePath, StringComparison.Ordinal);
        Assert.DoesNotContain("outside-workspace", byOutsidePath, StringComparison.Ordinal);
        Assert.DoesNotContain("read  ", byWorkspace, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProjectProperties_AnswersWhatMsBuildEvaluatedNotWhatTheProjectFileDeclares()
    {
        var text = await server.CallAsync("project_properties", new() { ["project"] = Project });

        Assert.False(text.StartsWith("0 properties", StringComparison.Ordinal), text);
        Assert.Contains("TargetFramework = net11.0", text, StringComparison.Ordinal);
        Assert.Contains("Directory.Build.props", text, StringComparison.Ordinal);
        Assert.Single(text.Split('\n'), line => line.StartsWith("TargetFramework = ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ProjectProperties_WithAName_KeepsOnlyThatProperty()
    {
        var text = await server.CallAsync("project_properties", new() { ["project"] = Project, ["name"] = "TargetFramework" });

        Assert.Contains("TargetFramework = net11.0", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Nullable = ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListProjects_WithAPath_NamesTheProjectThatCompilesIt()
    {
        var text = await server.CallAsync("list_projects", new() { ["path"] = "src/Fixture.Trading/OrderService.cs" });

        Assert.Contains("Fixture.Trading", text, StringComparison.Ordinal);
        Assert.Contains("compile", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListProjects_ForAPathNoProjectCompiles_SaysSoInsteadOfNamingOne()
    {
        var text = await server.CallAsync("list_projects", new() { ["path"] = "appsettings.json" });

        Assert.Contains("0 projects", text, StringComparison.Ordinal);
        Assert.Contains("not compile-gated", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PackageList_WithVulnerable_AnswersFromTheResolvedGraphInsteadOfTheProjectFile()
    {
        var declared = await server.CallAsync("package_list", new() { ["project"] = Project });
        var audited = await server.CallAsync("package_list", new() { ["project"] = Project, ["vulnerable"] = true });

        Assert.Contains("references", declared, StringComparison.Ordinal);
        Assert.Contains("vulnerable packages", audited, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR Internal", audited, StringComparison.Ordinal);
        Assert.DoesNotContain("references", audited, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListProjects_WithProperties_PrintsTheEvaluatedValueBesideEachProject()
    {
        var text = await server.CallAsync("list_projects", new()
        {
            ["properties"] = "TargetFramework,IsPackable,NoSuchPropertyAnywhere",
        });

        Assert.Contains("TargetFramework=net11.0", text, StringComparison.Ordinal);
        Assert.Contains("IsPackable=true", text, StringComparison.Ordinal);
        Assert.Contains("NoSuchPropertyAnywhere=(unset)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListProjects_WithBothPathAndProperties_RefusesInsteadOfAnsweringOneOfThem()
    {
        var text = await server.CallAsync("list_projects", new()
        {
            ["path"] = Project,
            ["properties"] = "TargetFramework",
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("properties=", text, StringComparison.Ordinal);
    }

    private const string StyledProject =
        "<Project Sdk=\"Microsoft.NET.Sdk\">\n\n    <PropertyGroup>\n        <TargetFramework>net10.0</TargetFramework>\n        <Nullable>enable</Nullable>\n    </PropertyGroup>\n\n    <ItemGroup>\n        <PackageReference Include=\"Serilog\" Version=\"3.0.0\"/>\n        <Compile Remove=\"gone.cs\"/>\n    </ItemGroup>\n\n</Project>";

    private static string[] DifferentLines(string before, string after)
    {
        var left = before.Split('\n');
        var right = after.Split('\n');

        Assert.Equal(left.Length, right.Length);

        return [.. right.Where((line, index) => !string.Equals(line, left[index], StringComparison.Ordinal))];
    }

    [Fact]
    public async Task ProjectSetProperty_ChangesOnlyTheLineItTargets_LeavingEveryOtherLineByteIdentical()
    {
        const string relative = "styled-property-probe.csproj";
        var path = Path.Combine(TerseServerFixture.FixtureRoot, relative);

        await File.WriteAllTextAsync(path, StyledProject, TestContext.Current.CancellationToken);

        try
        {
            var text = await server.CallAsync("project_set_property", new()
            {
                ["project"] = relative,
                ["name"] = "Nullable",
                ["value"] = "annotations",
            });

            var after = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
            Assert.Contains(relative + "  changedLines=1", text, StringComparison.Ordinal);
            Assert.DoesNotContain(TerseServerFixture.FixtureRoot, text, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(["        <Nullable>annotations</Nullable>"], DifferentLines(StyledProject, after));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task PackageRemove_DeletesOnlyItsOwnLine_LeavingEveryOtherLineByteIdentical()
    {
        const string relative = "styled-package-probe.csproj";
        var path = Path.Combine(TerseServerFixture.FixtureRoot, relative);

        await File.WriteAllTextAsync(path, StyledProject, TestContext.Current.CancellationToken);

        try
        {
            var text = await server.CallAsync("package_remove", new() { ["project"] = relative, ["package"] = "Serilog" });
            var after = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
            Assert.Equal(
                StyledProject.Split('\n').Where(line => !line.Contains("Serilog", StringComparison.Ordinal)),
                after.Split('\n'));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private const string DeclaredProject =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Project Sdk=\"Microsoft.NET.Sdk\">\n    <PropertyGroup>\n        <Nullable>enable</Nullable>\n    </PropertyGroup>\n</Project>\n";

    [Fact]
    public async Task ProjectSetProperty_OnAFileWithADeclarationAndATrailingNewline_AddsNeitherABlankLineNorANewline()
    {
        const string relative = "declared-probe.csproj";
        var path = Path.Combine(TerseServerFixture.FixtureRoot, relative);

        await File.WriteAllTextAsync(path, DeclaredProject, TestContext.Current.CancellationToken);

        try
        {
            var text = await server.CallAsync("project_set_property", new()
            {
                ["project"] = relative,
                ["name"] = "Nullable",
                ["value"] = "annotations",
            });

            var after = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
            Assert.Contains("changedLines=1", text, StringComparison.Ordinal);
            Assert.Equal(["        <Nullable>annotations</Nullable>"], DifferentLines(DeclaredProject, after));
        }
        finally
        {
            File.Delete(path);
        }
    }
}

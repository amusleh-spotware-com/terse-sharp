namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class RefactorToolsE2ETests(TerseServerFixture server)
{
    [Fact]
    public async Task ExtractInterface_WithDryRun_DeclaresThePublicMembers()
    {
        var text = await server.CallAsync("extract_interface", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["interfaceName"] = "IOrderService",
            ["dryRun"] = true,
        });

        Assert.Contains("interface IOrderService", text, StringComparison.Ordinal);
        Assert.Contains("Submit", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExtractInterface_OnAMethodId_IsRefused()
    {
        var text = await server.CallAsync("extract_interface", new()
        {
            ["typeSymbolId"] = "M:Fixture.Trading.OrderService.Unused",
            ["interfaceName"] = "INope",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MoveTypeToFile_WhenTheTypeAlreadyOwnsItsFile_IsRefused()
    {
        var text = await server.CallAsync("move_type_to_file", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("already lives in its own file", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MoveTypeToNamespace_WithDryRun_RewritesTheNamespace()
    {
        var text = await server.CallAsync("move_type_to_namespace", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderRouter",
            ["targetNamespace"] = "Fixture.Routing",
            ["dryRun"] = true,
        });

        Assert.Contains("Fixture.Routing", text, StringComparison.Ordinal);
        Assert.Contains("dryRun", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangeSignature_WithDryRun_RewritesTheParameterList()
    {
        var text = await server.CallAsync("change_signature", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Unused",
            ["parameters"] = "int factor",
            ["dryRun"] = true,
        });

        Assert.Contains("int factor", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangeSignature_WithAnUnparseableList_IsRefused()
    {
        var text = await server.CallAsync("change_signature", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Unused",
            ["parameters"] = "int (((",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UndoLastChange_OnAFreshWorkspaceWithNothingApplied_SaysSo()
    {
        var fresh = await TerseServerProcess.StartAsync(
            TerseServerFixture.FixtureRoot,
            [
                TerseServerFixture.ServerAssemblyPath(),
                "serve",
                "--workspace",
                Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx"),
            ],
            TestContext.Current.CancellationToken);

        try
        {
            var text = await fresh.CallAsync("undo_last_change", [], TestContext.Current.CancellationToken);

            Assert.Contains("nothing to undo", text, StringComparison.Ordinal);
        }
        finally
        {
            await fresh.StopAsync();
        }
    }

    [Fact]
    public async Task ExtractInterface_WhenApplied_WritesTheNewDocumentToDisk()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: false, TestContext.Current.CancellationToken);

        var text = await solution.CallAsync("extract_interface", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["interfaceName"] = "IExtractedOrders",
        });

        Assert.Contains("changedLines=", text, StringComparison.Ordinal);

        var created = Path.Combine(solution.ProjectDirectory, "IExtractedOrders.cs");

        Assert.True(File.Exists(created), created);

        var content = await File.ReadAllTextAsync(created, TestContext.Current.CancellationToken);

        Assert.Contains("interface IExtractedOrders", content, StringComparison.Ordinal);
        Assert.Contains("Submit", content, StringComparison.Ordinal);

        Assert.Contains(
            "IExtractedOrders",
            await solution.CallAsync("get_symbol", new() { ["symbolId"] = "T:Fixture.Trading.IExtractedOrders" }),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task UndoLastChange_AfterEditingAFileTheSessionCreated_ActuallyRevertsIt()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: false, TestContext.Current.CancellationToken);

        await solution.CallAsync("extract_interface", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["interfaceName"] = "IUndoProbe",
        });

        var created = Path.Combine(solution.ProjectDirectory, "IUndoProbe.cs");
        var extracted = await File.ReadAllTextAsync(created, TestContext.Current.CancellationToken);

        var added = await solution.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.IUndoProbe",
            ["declaration"] = "int Probe();",
        });

        Assert.Contains("changedLines=", added, StringComparison.Ordinal);
        Assert.Contains("int Probe();", await File.ReadAllTextAsync(created, TestContext.Current.CancellationToken), StringComparison.Ordinal);

        Assert.Contains("reverted", await solution.CallAsync("undo_last_change", []), StringComparison.Ordinal);
        Assert.Equal(extracted, await File.ReadAllTextAsync(created, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task UndoLastChange_AfterATypeWasMovedToANewFile_PutsItBackAndDeletesTheFile()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, TestContext.Current.CancellationToken);
        var origin = Path.Combine(solution.ProjectDirectory, "Awkward.cs");
        var created = Path.Combine(solution.ProjectDirectory, "IHandler.cs");
        var before = await File.ReadAllTextAsync(origin, TestContext.Current.CancellationToken);

        await solution.CallAsync("move_type_to_file", new() { ["typeSymbolId"] = "T:Fixture.Trading.IHandler" });

        Assert.True(File.Exists(created));

        var undone = await solution.CallAsync("undo_last_change", []);

        Assert.Contains("reverted the last change\ndeleted  ", undone, StringComparison.Ordinal);
        Assert.False(File.Exists(created));
        Assert.Equal(before, await File.ReadAllTextAsync(origin, TestContext.Current.CancellationToken));
        Assert.StartsWith("0 diagnostics", await solution.CallAsync("get_diagnostics", new() { ["minSeverity"] = "error" }), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_DeletingABrokenFile_DropsItsErrors_AndUndoBringsFileAndErrorsBack()
    {
        const string Broken = "namespace Fixture.Trading;\n\npublic static class DeleteProbe\n{\n    public static int Probe() => \"text\";\n}\n";
        Dictionary<string, object?> delete = new() { ["path"] = "src/Fixture.Trading/DeleteProbe.cs", ["delete"] = true, ["force"] = true };
        Dictionary<string, object?> errors = new() { ["minSeverity"] = "error" };

        await using var solution = await TerseTempSolution.StartAsync(watch: true, TestContext.Current.CancellationToken);
        var probe = Path.Combine(solution.ProjectDirectory, "DeleteProbe.cs");

        await solution.CallAsync("write_text", new() { ["path"] = "src/Fixture.Trading/DeleteProbe.cs", ["content"] = Broken, ["force"] = true, ["allowErrors"] = true });
        Assert.Contains("CS0029", await solution.CallAsync("get_diagnostics", errors), StringComparison.Ordinal);

        var written = await File.ReadAllBytesAsync(probe, TestContext.Current.CancellationToken);

        Assert.Contains("write_text deleted  src/Fixture.Trading/DeleteProbe.cs", await solution.CallAsync("write_text", delete), StringComparison.Ordinal);
        Assert.StartsWith("0 diagnostics", await solution.CallAsync("get_diagnostics", errors), StringComparison.Ordinal);

        Assert.Contains("reverted the last change\nrestored  ", await solution.CallAsync("undo_last_change", []), StringComparison.Ordinal);
        Assert.Equal(written, await File.ReadAllBytesAsync(probe, TestContext.Current.CancellationToken));
        Assert.Contains("CS0029", await solution.CallAsync("get_diagnostics", errors), StringComparison.Ordinal);

        await solution.CallAsync("write_text", delete);
        Assert.False(File.Exists(probe));
        Assert.StartsWith("0 diagnostics", await solution.CallAsync("get_diagnostics", errors), StringComparison.Ordinal);
    }

    [Fact]
    public async Task UndoLastChange_WhenTheCreatedFileWasSavedSince_KeepsItAndSaysWhy()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: false, TestContext.Current.CancellationToken);
        var created = Path.Combine(solution.ProjectDirectory, "IUndoProbe.cs");

        await solution.CallAsync("extract_interface", new() { ["typeSymbolId"] = "T:Fixture.Trading.OrderService", ["interfaceName"] = "IUndoProbe" });

        var saved = await File.ReadAllTextAsync(created, TestContext.Current.CancellationToken) + "// mine\n";
        await File.WriteAllTextAsync(created, saved, TestContext.Current.CancellationToken);

        var undone = await solution.CallAsync("undo_last_change", []);

        Assert.Contains("nothing to undo - 1 snapshot(s) were dropped after an external change to ", undone, StringComparison.Ordinal);
        Assert.Contains("IUndoProbe.cs", undone, StringComparison.Ordinal);
        Assert.Equal(saved, await File.ReadAllTextAsync(created, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MoveTypeToFile_WhenApplied_WritesTheTypeOutAndRemovesItFromTheOrigin()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: false, TestContext.Current.CancellationToken);

        var origin = Path.Combine(solution.ProjectDirectory, "Awkward.cs");
        var text = await solution.CallAsync("move_type_to_file", new() { ["typeSymbolId"] = "T:Fixture.Trading.IHandler" });

        Assert.Contains("changedLines=", text, StringComparison.Ordinal);

        var created = Path.Combine(solution.ProjectDirectory, "IHandler.cs");

        Assert.True(File.Exists(created), created);
        Assert.Contains(
            "interface IHandler",
            await File.ReadAllTextAsync(created, TestContext.Current.CancellationToken),
            StringComparison.Ordinal);

        Assert.DoesNotContain(
            "interface IHandler",
            await File.ReadAllTextAsync(origin, TestContext.Current.CancellationToken),
            StringComparison.Ordinal);

        Assert.Contains(
            "IHandler",
            await solution.CallAsync("get_symbol", new() { ["symbolId"] = "T:Fixture.Trading.IHandler" }),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("move_type_to_file", "IHandler.cs")]
    [InlineData("extract_interface", "IHandlers.cs")]
    public async Task MoveOrExtract_WhenTheTargetFileExists_IsRefusedAndTouchesNothing(string tool, string target)
    {
        const string Other = "namespace Fixture.Trading;\n\npublic sealed class Other;\n";

        await using var solution = await TerseTempSolution.StartAsync(watch: false, TestContext.Current.CancellationToken, root => File.WriteAllTextAsync(Path.Combine(root, "src", "Fixture.Trading", target), Other));
        var origin = Path.Combine(solution.ProjectDirectory, "Awkward.cs");
        var before = await File.ReadAllTextAsync(origin, TestContext.Current.CancellationToken);

        var refused = await solution.CallAsync(tool, tool is "extract_interface"
            ? new() { ["typeSymbolId"] = "T:Fixture.Trading.OrderService", ["interfaceName"] = "IHandlers" }
            : new() { ["typeSymbolId"] = "T:Fixture.Trading.IHandler" });

        Assert.StartsWith("ERROR NameTaken: ", refused, StringComparison.Ordinal);
        Assert.Contains(target, refused, StringComparison.Ordinal);
        Assert.Equal(Other, await File.ReadAllTextAsync(Path.Combine(solution.ProjectDirectory, target), TestContext.Current.CancellationToken));
        Assert.Equal(before, await File.ReadAllTextAsync(origin, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MoveTypeToFile_WhenTheSiblingLivesInASubdirectory_WritesTheNewFileBesideIt()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: false, TestContext.Current.CancellationToken);

        var text = await solution.CallAsync("move_type_to_file", new() { ["typeSymbolId"] = "T:Fixture.Trading.Views.ShellView" });

        var beside = Path.Combine(solution.ProjectDirectory, "Views", "ShellView.cs");
        var flattened = Path.Combine(solution.ProjectDirectory, "ShellView.cs");

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains(Path.Combine("Views", "ShellView.cs"), text, StringComparison.Ordinal);
        Assert.False(File.Exists(flattened), "move_type_to_file flattened the new file onto the project root: " + flattened);
        Assert.True(File.Exists(beside), "move_type_to_file reported a nested path it never wrote: " + beside);
    }

    private const string LiftProbe = "src/Fixture.Trading/LiftProbe.cs";
    private const string LiftProbeContent = "namespace Fixture.Trading;\n\npublic sealed class LiftProbe\n{\n    public int Count => LiftProbe.Ledger.Empty.Count;\n\n    private sealed record Ledger(int Count)\n    {\n        public static LiftProbe.Ledger Empty { get; } = new(0);\n    }\n}\n";

    [Fact]
    public async Task MoveTypeToNamespace_ForANestedPrivateRecord_LiftsItToNamespaceLevelAsInternalAndUnqualifiesItsReferences()
    {
        await server.CallAsync("write_text", new() { ["path"] = LiftProbe, ["content"] = LiftProbeContent, ["force"] = true });

        try
        {
            var text = await server.CallAsync("move_type_to_namespace", new()
            {
                ["typeSymbolId"] = "T:Fixture.Trading.LiftProbe.Ledger",
                ["dryRun"] = true,
            });

            Assert.Contains("-    private sealed record Ledger(int Count)", text, StringComparison.Ordinal);
            Assert.Contains("+internal sealed record Ledger(int Count)", text, StringComparison.Ordinal);
            Assert.Contains("public static Ledger Empty { get; } = new(0);", text, StringComparison.Ordinal);
            Assert.Contains("+    public int Count => Ledger.Empty.Count;", text, StringComparison.Ordinal);
            Assert.DoesNotContain("would be rolled back", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = LiftProbe, ["delete"] = true, ["force"] = true });
        }
    }

    [Theory]
    [InlineData("move_type_to_file", "Second.cs")]
    [InlineData("extract_interface", "ISecond.cs")]
    public async Task MoveOrExtract_OutOfALinkedFile_LandsWhereTheProjectCompilesItAndNamesThatPath(string tool, string created)
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: false, TestContext.Current.CancellationToken, LinkedAsync);

        var text = await solution.CallAsync(tool, tool is "extract_interface"
            ? new() { ["typeSymbolId"] = "T:Fixture.Trading.Second", ["interfaceName"] = "ISecond" }
            : new() { ["typeSymbolId"] = "T:Fixture.Trading.Second" });
        var built = await solution.CallAsync("build", new() { ["project"] = "Fixture.Trading" });

        Assert.Contains(Path.Combine("src", "Fixture.Trading", created), text, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(solution.ProjectDirectory, created)), text);
        Assert.False(File.Exists(Path.Combine(solution.ProjectDirectory, "..", "Shared", created)), text);
        Assert.StartsWith("build ok", built, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MoveTypeToFile_ForTheOnlyTypeOfAFileTheProjectLists_IsRefusedAndKeepsTheFile()
    {
        const string Alone = "namespace Fixture.Trading;\n\npublic sealed class Alone;\n";

        await using var solution = await TerseTempSolution.StartAsync(watch: false, TestContext.Current.CancellationToken, async root =>
        {
            await LinkedAsync(root);
            await File.WriteAllTextAsync(Path.Combine(root, "src", "Shared", "Link.cs"), Alone);
        });

        var refused = await solution.CallAsync("move_type_to_file", new() { ["typeSymbolId"] = "T:Fixture.Trading.Alone" });

        Assert.StartsWith("ERROR InvalidArgument: ", refused, StringComparison.Ordinal);
        Assert.Contains("Fixture.Trading.csproj lists Link.cs by name", refused, StringComparison.Ordinal);
        Assert.Equal(Alone, await File.ReadAllTextAsync(Path.Combine(solution.ProjectDirectory, "..", "Shared", "Link.cs"), TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Path.Combine(solution.ProjectDirectory, "Alone.cs")));
    }

    private static async Task LinkedAsync(string root)
    {
        var project = Path.Combine(root, "src", "Fixture.Trading", "Fixture.Trading.csproj");
        var text = await File.ReadAllTextAsync(project);

        Directory.CreateDirectory(Path.Combine(root, "src", "Shared"));
        await File.WriteAllTextAsync(Path.Combine(root, "src", "Shared", "Link.cs"), "namespace Fixture.Trading;\n\npublic sealed class First\n{\n    public int Of(Second second) => second.Count();\n}\n\npublic sealed class Second\n{\n    public int Count() => 1;\n}\n");
        await File.WriteAllTextAsync(project, text.Replace("</Project>", "<ItemGroup><Compile Include=\"../Shared/Link.cs\" Link=\"Link.cs\" /></ItemGroup></Project>", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Ledger.cs")]
    [InlineData("LiftProbe.cs")]
    public async Task MoveTypeToNamespace_OfANestedType_WhenAFileHasItsName_StaysInItsOwnFile(string host)
    {
        const string Other = "namespace Fixture.Trading;\n\npublic sealed class Other;\n";

        await using var solution = await TerseTempSolution.StartAsync(watch: false, TestContext.Current.CancellationToken, async root =>
        {
            var project = Path.Combine(root, "src", "Fixture.Trading");

            await File.WriteAllTextAsync(Path.Combine(project, "Ledger.cs"), Other);
            await File.WriteAllTextAsync(Path.Combine(project, host), LiftProbeContent);
        });
        var path = Path.Combine(solution.ProjectDirectory, host);

        var text = await solution.CallAsync("move_type_to_namespace", new() { ["typeSymbolId"] = "T:Fixture.Trading.LiftProbe.Ledger" });

        Assert.Contains("changedLines=", text, StringComparison.Ordinal);
        Assert.Contains("\ninternal sealed record Ledger(int Count)", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MoveTypeToNamespace_ForANestedTypeAndAnotherNamespace_RefusesAndNamesTheFileNamespace()
    {
        const string Probe = "src/Fixture.Trading/LiftRefusalProbe.cs";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = LiftProbeContent.Replace("LiftProbe", "LiftRefusalProbe", StringComparison.Ordinal), ["force"] = true });

        try
        {
            var text = await server.CallAsync("move_type_to_namespace", new()
            {
                ["typeSymbolId"] = "T:Fixture.Trading.LiftRefusalProbe.Ledger",
                ["targetNamespace"] = "Fixture.Routing",
                ["dryRun"] = true,
            });

            Assert.StartsWith("ERROR", text, StringComparison.Ordinal);
            Assert.Contains("lifted into its own file's namespace Fixture.Trading", text, StringComparison.Ordinal);
            Assert.Contains("remedy: pass targetNamespace=Fixture.Trading or omit it", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task MoveTypeToNamespace_ForANestedPublicClassOfAPublicType_KeepsItPublic()
    {
        var text = await server.CallAsync("move_type_to_namespace", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.ExactSaturation.S001",
            ["targetNamespace"] = "Fixture.Trading",
            ["dryRun"] = true,
        });

        Assert.Contains("-    public static class S001 { public const int Saturate = 1; }", text, StringComparison.Ordinal);
        Assert.Contains("+public static class S001 { public const int Saturate = 1; }", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MoveTypeToNamespace_RenamingANamespace_WritesNoSpaceBeforeTheNewName()
    {
        var text = await server.CallAsync("move_type_to_namespace", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderRouter",
            ["targetNamespace"] = "Fixture.Routing",
            ["dryRun"] = true,
        });

        Assert.Contains("+namespace Fixture.Routing", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Fixture.Routing ;", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangeSignature_AddingAParameterWithAnArgument_RewritesEveryCallerInTheDryRun()
    {
        var text = await server.CallAsync("change_signature", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)",
            ["parameters"] = "Order order, int attempts",
            ["arguments"] = "attempts: 1",
            ["dryRun"] = true,
        });

        Assert.Contains("public bool Submit(Order order, int attempts) => repository.Submit(order);", text, StringComparison.Ordinal);
        Assert.Contains("Submit(order, 1) && Submit(order, 1)", text, StringComparison.Ordinal);
        Assert.Contains("service.Submit(order, 1)", text, StringComparison.Ordinal);
        Assert.Matches(@"errors=\d+ \(\+0\)", text);
        Assert.DoesNotContain("would be rolled back", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangeSignature_WithAnArgumentForAKeptParameter_IsRefused()
    {
        var text = await server.CallAsync("change_signature", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)",
            ["parameters"] = "Order order",
            ["arguments"] = "order: null",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("does not name a parameter the new list adds", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangeSignature_OnAnExpressionBodiedMethod_KeepsTheSpaceBeforeTheArrow()
    {
        var text = await server.CallAsync("change_signature", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Unused",
            ["parameters"] = "int factor",
            ["dryRun"] = true,
        });

        Assert.Matches(@"public int Unused\(int factor\) (=>|\{)", text);
    }

    [Fact]
    public async Task ChangeSignature_OnAnImplementationCalledThroughItsInterface_RefusesAndNamesTheCallItCannotRewrite()
    {
        var text = await server.CallAsync("change_signature", new()
        {
            ["symbolId"] = "M:Fixture.Trading.InMemoryOrderRepository.Submit(Fixture.Trading.Order)",
            ["parameters"] = "Order order, int attempts",
            ["arguments"] = "attempts: 1",
            ["dryRun"] = true,
        });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("cannot be rewritten by parameter name, so nothing was changed", text, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs:", text, StringComparison.Ordinal);
    }
}

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class EditToolsE2ETests(TerseServerFixture server)
{
    private const string UnusedMethod = "M:Fixture.Trading.OrderService.Unused";
    private static readonly string OrderServicePath =
        Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "OrderService.cs");

    [Fact]
    public async Task ReplaceSymbolBody_WithDryRun_ReportsTheDiagnosticCountsTheEditWouldLeave()
    {
        var text = await server.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = UnusedMethod,
            ["body"] = "{ return 9; }",
            ["dryRun"] = true,
        });

        Assert.Contains("errors=0 (+0)", text, StringComparison.Ordinal);
        Assert.Contains("warnings=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbolBody_WithDryRun_ReturnsDiffAndLeavesTheFileUntouched()
    {
        var before = await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken);

        var text = await server.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = UnusedMethod,
            ["body"] = "{ return 9; }",
            ["dryRun"] = true,
        });

        Assert.Contains("dryRun", text, StringComparison.Ordinal);
        Assert.Contains("+", text, StringComparison.Ordinal);
        Assert.Equal(before, await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReplaceSymbolBody_ThatWouldNotCompile_IsRolledBack()
    {
        var before = await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken);

        var text = await server.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = UnusedMethod,
            ["body"] = "{ return \"not an int\"; }",
            ["dryRun"] = false,
        });

        Assert.Contains("ERROR CompileRegression", text, StringComparison.Ordinal);
        Assert.Equal(before, await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DeleteSymbol_WithLiveReferences_IsRefusedAndListsThem()
    {
        var text = await server.CallAsync("delete_symbol", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)",
            ["force"] = false,
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("usages", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameSymbol_WithDryRun_TouchesEveryReferencingFile()
    {
        var text = await server.CallAsync("rename_symbol", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)",
            ["newName"] = "SubmitAsync",
            ["dryRun"] = true,
        });

        Assert.Contains("OrderService.cs", text, StringComparison.Ordinal);
        Assert.Contains("OrderRouter.cs", text, StringComparison.Ordinal);
        Assert.Contains("2 files changed", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameSymbol_WithAnInvalidIdentifier_IsRefused()
    {
        var text = await server.CallAsync("rename_symbol", new()
        {
            ["symbolId"] = UnusedMethod,
            ["newName"] = "9not valid",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameSymbol_WithRenameFile_RenamesTheTypeAndTheFileNamedAfterIt()
    {
        var directory = System.IO.Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading");
        var original = System.IO.Path.Combine(directory, "TwinBravo.cs");
        var renamed = System.IO.Path.Combine(directory, "TwinCharlie.cs");
        var stamp = File.GetLastWriteTimeUtc(original);
        var content = await File.ReadAllBytesAsync(original, TestContext.Current.CancellationToken);
        var preview = await server.CallAsync("rename_symbol", new() { ["symbolId"] = "T:Fixture.Trading.TwinBravo", ["newName"] = "TwinCharlie", ["renameFile"] = true, ["dryRun"] = true });

        try
        {
            var text = await server.RenameWithFileAsync("T:Fixture.Trading.TwinBravo", "TwinCharlie", () => PutBackAsync(original, renamed, content, stamp));

            Assert.Contains("renameFile=true renames TwinBravo.cs to TwinCharlie.cs", preview, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
            Assert.True(File.Exists(renamed), text);
            Assert.False(File.Exists(original), text);
            Assert.Contains("public sealed class TwinCharlie", await File.ReadAllTextAsync(renamed, TestContext.Current.CancellationToken), StringComparison.Ordinal);

            var landed = await File.ReadAllBytesAsync(renamed, TestContext.Current.CancellationToken);
            var restored = await server.RenameWithFileAsync("T:Fixture.Trading.TwinCharlie", "TwinBravo", () => PutBackAsync(renamed, original, landed, DateTime.UtcNow));

            Assert.True(File.Exists(original), restored);
            Assert.False(File.Exists(renamed), restored);
        }
        finally
        {
            await PutBackAsync(original, renamed, content, stamp);
        }
    }

    [Fact]
    public async Task RenameSymbol_WithRenameFile_WhenTheFileItRetiresIsBrieflyHeld_StillDeletesIt()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var directory = System.IO.Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading");
        var original = System.IO.Path.Combine(directory, "TwinBravo.cs");
        var renamed = System.IO.Path.Combine(directory, "TwinCharlie.cs");
        var stamp = File.GetLastWriteTimeUtc(original);
        var content = await File.ReadAllBytesAsync(original, cancellation);

        try
        {
            await server.RenameWithFileAsync("T:Fixture.Trading.TwinBravo", "TwinCharlie", () => PutBackAsync(original, renamed, content, stamp));
            var held = new FileStream(renamed, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var call = server.CallAsync("rename_symbol", new() { ["symbolId"] = "T:Fixture.Trading.TwinCharlie", ["newName"] = "TwinBravo", ["renameFile"] = true });
            await ReleasedOnceRecreatedAsync(held, original, call, cancellation);
            var text = await call;

            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
            Assert.Contains("TwinCharlie.cs - the type was its only declaration", text, StringComparison.Ordinal);
            Assert.False(File.Exists(renamed), text);
        }
        finally
        {
            await PutBackAsync(original, renamed, content, stamp);
        }
    }

    private static async Task ReleasedOnceRecreatedAsync(FileStream held, string recreated, Task call, CancellationToken cancellationToken)
    {
        await using (held)
        {
            while (!File.Exists(recreated) && !call.IsCompleted)
                await Task.Delay(10, cancellationToken);

            if (!call.IsCompleted)
                await Task.Delay(100, cancellationToken);
        }
    }

    private static async Task PutBackAsync(string original, string renamed, byte[] content, DateTime stamp)
    {
        if (File.Exists(renamed))
            File.Delete(renamed);

        var current = File.Exists(original) ? await File.ReadAllBytesAsync(original) : [];

        if (!content.AsSpan().SequenceEqual(current))
            await File.WriteAllBytesAsync(original, content);

        File.SetLastWriteTimeUtc(original, stamp);
    }

    [Fact]
    public async Task GetSymbolSource_ForAnExplicitImplementationNamedByItsHashSpelling_ResolvesIt()
    {
        var text = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "Awkward.Fixture#Trading#IHandler#Handle" });

        Assert.Contains("int IHandler.Handle(int value) => seed - value;", text, StringComparison.Ordinal);
        Assert.DoesNotContain("NOT_RESOLVED", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_PairingAnExplicitImplementationWithItsOwnDeclaration_IsNotRefusedAsMisnamed()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolIds"] = new[] { "M:Fixture.Trading.Awkward.Fixture#Trading#IHandler#Handle(System.Int32)~System.Int32", "Awkward.Ordinary" },
            ["declarations"] = new[] { "int IHandler.Handle(int value) => seed + value;", "public int Ordinary(int value) => value + 1;" },
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("+    int IHandler.Handle(int value) => seed + value;", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public int Ordinary(int value)\n{\n    return value;\n}\n\nprivate int Extra()\n{\n    return 0;\n}")]
    [InlineData("public int Ordinary(int value)\n{\n    return value;\n}\nprivate int Extra()\n{\n    return 0;\n}")]
    public async Task ReplaceSymbol_WithTwoMembersInOneDeclaration_SeparatesThemByOneBlankLine(string declaration)
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "Awkward.Ordinary",
            ["declaration"] = declaration,
            ["dryRun"] = true,
            ["verbose"] = true,
        });

        Assert.Matches(@"\+    \}\r?\n\+\r?\n\+    private int Extra\(\)", text);
    }

    [Fact]
    public async Task AddMember_WithDryRun_ShowsTheInsertedMember()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = "public int Added() => 1;",
            ["dryRun"] = true,
        });

        Assert.Contains("+", text, StringComparison.Ordinal);
        Assert.Contains("Added", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_OnABodilessPositionalRecord_OpensABlockBodyAroundTheNewMember()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.Order",
            ["declaration"] = "public int Probe => 1;",
            ["dryRun"] = true,
        });

        Assert.Contains("errors=0 (+0)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("rolled back", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Volume) public", text, StringComparison.Ordinal);
        Assert.Matches(@"\+public sealed record Order\(string Symbol, decimal Volume\)\r?\n\+\{\r?\n\+    public int Probe => 1;\r?\n\+\}", text);
    }

    [Fact]
    public async Task AddMember_OnABodilessClass_OpensABlockBodyAroundTheNewMember()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.Alpha.DuplicatedName",
            ["declaration"] = "public int Probe => 1;",
            ["dryRun"] = true,
        });

        Assert.Contains("errors=0 (+0)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("rolled back", text, StringComparison.Ordinal);
        Assert.DoesNotContain("DuplicatedName public", text, StringComparison.Ordinal);
        Assert.Matches(@"\+public sealed class DuplicatedName\r?\n\+\{\r?\n\+    public int Probe => 1;\r?\n\+\}", text);
    }

    [Fact]
    public async Task AddMember_WithTypeSymbolIdsNamingTwoBodilessTypes_OpensABlockBodyInEach()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolIds"] = new[] { "T:Fixture.Trading.Order", "T:Fixture.Trading.Alpha.DuplicatedName" },
            ["declarations"] = new[] { "public int Probe => 1;", "public int Probe => 2;" },
            ["dryRun"] = true,
        });

        Assert.Contains("errors=0 (+0)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("rolled back", text, StringComparison.Ordinal);
        Assert.Matches(@"\+public sealed record Order\(string Symbol, decimal Volume\)\r?\n\+\{\r?\n\+    public int Probe => 1;\r?\n\+\}", text);
        Assert.Matches(@"\+public sealed class DuplicatedName\r?\n\+\{\r?\n\+    public int Probe => 2;\r?\n\+\}", text);
    }

    [Fact]
    public async Task ReplaceSymbol_WithSeveralMembers_ReplacesTheTargetWithAllOfThem()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)",
            ["declaration"] = "public bool Submit(Order order) => repository.Submit(order);\npublic int Extra() => 1;",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("Extra", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithSeveralMembers_AddsThemInOneEdit()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = "public int One() => 1;\npublic int Two() => 2;",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("One", text, StringComparison.Ordinal);
        Assert.Contains("Two", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithAMalformedDeclaration_IsStillRefused()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = "public int Broken( => 1;",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithAnAmbiguousMatch_IsRefused()
    {
        var text = await server.CallAsync("edit_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderService.cs",
            ["oldText"] = "order",
            ["newText"] = "request",
            ["dryRun"] = true,
            ["force"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("expected exactly 1", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_OnACsFileAProjectCompiles_AppliesWithoutForceThroughTheCompileGate()
    {
        var rolledBack = await server.CallAsync("edit_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderService.cs",
            ["oldText"] = "public int Unused() => 7;",
            ["newText"] = "public int Unused() => MissingHelperNobodyDeclares();",
            ["dryRun"] = true,
        });
        var previewed = await server.CallAsync("edit_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderService.cs",
            ["oldText"] = "public int Unused() => 7;",
            ["newText"] = "public int Unused() => 8;",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("is a C# file", rolledBack, StringComparison.Ordinal);
        Assert.Contains("would be rolled back", rolledBack, StringComparison.Ordinal);
        Assert.Contains("MissingHelperNobodyDeclares", rolledBack, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", previewed, StringComparison.Ordinal);
        Assert.Contains("=> 8;", previewed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_Applied_ChangesTheFileOnDiskAndIsReadableBack()
    {
        var path = Path.Combine(TerseServerFixture.FixtureRoot, "scratch.json");

        try
        {
            var written = await server.CallAsync("write_text", new()
            {
                ["path"] = "scratch.json",
                ["content"] = "{ \"written\": true }\n",
                ["dryRun"] = false,
            });

            Assert.Equal("scratch.json  changedLines=1", written);
            Assert.Equal("{ \"written\": true }", (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).TrimEnd('\r', '\n'));

            var read = await server.CallAsync("read_text", new() { ["path"] = "scratch.json" });

            Assert.Contains("\"written\": true", read, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task WriteText_OutsideTheWorkspace_IsRefused()
    {
        var text = await server.CallAsync("write_text", new()
        {
            ["path"] = "../../escaped.txt",
            ["content"] = "no",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR OutOfWorkspace", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbolBody_OnSuccess_AnswersInOneLinePerFileAndKeepsTheDiffBehindVerbose()
    {
        var before = await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken);

        try
        {
            var quiet = await server.CallAsync("replace_symbol_body", new()
            {
                ["symbolId"] = UnusedMethod,
                ["body"] = "{ return 7; }",
            });

            var loud = await server.CallAsync("replace_symbol_body", new()
            {
                ["symbolId"] = UnusedMethod,
                ["body"] = "{ return 8; }",
                ["verbose"] = true,
            });

            Assert.DoesNotContain("@@", quiet, StringComparison.Ordinal);
            Assert.DoesNotContain("verbose=true", quiet, StringComparison.Ordinal);
            Assert.Contains("changedLines=", quiet, StringComparison.Ordinal);
            Assert.Contains("@@", loud, StringComparison.Ordinal);
            Assert.True(quiet.Length < loud.Length, quiet);
        }
        finally
        {
            await File.WriteAllTextAsync(OrderServicePath, before, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task WriteText_WithTheContentTheFileAlreadyHas_SaysItChangedNothing()
    {
        var path = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "OrderService.cs");
        var before = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        var written = File.GetLastWriteTimeUtc(path);
        var arguments = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["path"] = "src/Fixture.Trading/OrderService.cs",
            ["content"] = before,
            ["force"] = true,
        };

        try
        {
            await server.CallAsync("write_text", arguments);

            var text = await server.CallAsync("write_text", arguments);

            Assert.Equal(before, await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
            Assert.Contains("0 files changed", text, StringComparison.Ordinal);
            Assert.Contains("no change - the result is identical to what is already there", text, StringComparison.Ordinal);
        }
        finally
        {
            await File.WriteAllTextAsync(path, before, TestContext.Current.CancellationToken);
            File.SetLastWriteTimeUtc(path, written);
        }
    }

    private const string SubmitId = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)";
    private static readonly string[] SignatureChangeIds =
    [
        SubmitId,
    "M:Fixture.Trading.OrderService.SubmitTwice(Fixture.Trading.Order)",
    "M:Fixture.Trading.OrderRouter.Route(Fixture.Trading.Order)",
    "M:Fixture.Trading.OrderRouter.Retry(Fixture.Trading.Order)",
];
    private static readonly string[] SignatureChangeDeclarations =
    [
        "public bool Submit(Order order, bool urgent) => repository.Submit(order) && urgent;",
    "public bool SubmitTwice(Order order) => Submit(order, true) && Submit(order, true);",
    "public bool Route(Order order) => service.Submit(order, false);",
    "public bool Retry(Order order) => service.Submit(order, true);",
];

    [Fact]
    public async Task ReplaceSymbol_ChangingASignatureAlone_IsReportedAsARollback()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = SubmitId,
            ["declaration"] = SignatureChangeDeclarations[0],
            ["dryRun"] = true,
        });

        Assert.Contains("would be rolled back", text, StringComparison.Ordinal);
        Assert.Contains("OrderRouter.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WithABatchCarryingTheBrokenCallers_LandsAsOneCompileGatedEditAcrossBothFiles()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolIds"] = SignatureChangeIds,
            ["declarations"] = SignatureChangeDeclarations,
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("would be rolled back", text, StringComparison.Ordinal);
        Assert.Contains("2 files changed", text, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs", text, StringComparison.Ordinal);
        Assert.Contains("OrderRouter.cs", text, StringComparison.Ordinal);
        Assert.Contains("errors=0 (+0)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WithUnpairedBatchArrays_NamesBothCounts()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolIds"] = SignatureChangeIds,
            ["declarations"] = new[] { SignatureChangeDeclarations[0] },
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("symbolIds has 4 entries and declarations has 1", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbolBody_WithTheBodyThatIsAlreadyThere_ChangesNothingInsteadOfEatingTheBlankLine()
    {
        var text = await server.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = SubmitId,
            ["body"] = "=> repository.Submit(order)",
            ["dryRun"] = true,
        });

        Assert.Contains("0 files changed", text, StringComparison.Ordinal);
        Assert.Contains("identical to what is already there", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbolBody_TurningAnExpressionIntoABlock_LeavesTheBlankLineAfterTheMember()
    {
        var text = await server.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = UnusedMethod,
            ["body"] = "{\n    return 7;\n}",
            ["dryRun"] = true,
        });

        Assert.Contains("@@ -15,1 +15,4 @@", text, StringComparison.Ordinal);
        Assert.Contains("changedLines=4", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbolBody_WithABracelessBody_LaysTheBlockOutOverSeveralLinesLikeItsSiblings()
    {
        var text = await server.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = "OrderBook.Remove",
            ["body"] = "return false;",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("{ return false; }", text, StringComparison.Ordinal);
        Assert.Contains("@@ -22,9 +22,1 @@", text, StringComparison.Ordinal);
        Assert.Matches(@"\n\+ {8}return false;\r?\n", text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplaceSymbol_WithOverlappingBatchedEdits_IsRefusedInEitherOrder(bool innerFirst)
    {
        string[] ids = ["T:Fixture.Trading.OrderRouter", "M:Fixture.Trading.OrderRouter.Route(Fixture.Trading.Order)"];
        string[] bodies =
        [
            "public sealed class OrderRouter\n{\n    private readonly OrderService service;\n\n    public OrderRouter(OrderService service) => this.service = service;\n\n    public bool Route(Order order) => service.Submit(order);\n\n    public bool Retry(Order order) => !service.Submit(order);\n}",
        "public bool Route(Order order) => !service.Submit(order);",
    ];

        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolIds"] = innerFirst ? [ids[1], ids[0]] : ids,
            ["declarations"] = innerFirst ? [bodies[1], bodies[0]] : bodies,
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("overlap", text, StringComparison.Ordinal);
        Assert.DoesNotContain("1 files changed", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_RolledBackForAMissingUsing_NamesTheUsingsParameterAndTheRetryToken()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderBook",
            ["declaration"] = "public ImmutableArray<string> TrackedTags() => [];",
        });

        Assert.Contains("ERROR CompileRegression", text, StringComparison.Ordinal);
        Assert.Contains("CS0246", text, StringComparison.Ordinal);
        Assert.Contains("usings=[\"System.Collections.Immutable\"]", text, StringComparison.Ordinal);
        Assert.Contains("retryWith=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_RolledBackForARegressionWithNoImport_NamesNoImportItCannotProve()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderBook",
            ["declaration"] = "public int Unresolvable() => NoSuchHelperAnywhere(1);",
        });

        Assert.Contains("ERROR CompileRegression", text, StringComparison.Ordinal);
        Assert.DoesNotContain("usings=[", text, StringComparison.Ordinal);
        Assert.DoesNotContain("send these callers", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_RolledBackForANameInTwoNamespaces_NamesNeitherRatherThanGuessing()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderBook",
            ["declaration"] = "public DuplicatedName Ambiguous() => null!;",
        });

        Assert.Contains("ERROR CompileRegression", text, StringComparison.Ordinal);
        Assert.Contains("CS0246", text, StringComparison.Ordinal);
        Assert.DoesNotContain("usings=[", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_RolledBackForAMissingUsingBesideARealRegression_NamesNoImport()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderBook",
            ["declaration"] = "public ImmutableArray<int> Mixed() => NoSuchHelperAnywhere();",
        });

        Assert.Contains("ERROR CompileRegression", text, StringComparison.Ordinal);
        Assert.Contains("CS0246", text, StringComparison.Ordinal);
        Assert.DoesNotContain("usings=[", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_DryRunForAMissingUsing_NamesTheUsingsParameterItWouldNeed()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderBook",
            ["declaration"] = "public ImmutableArray<string> PreviewedTags() => [];",
            ["dryRun"] = true,
        });

        Assert.Contains("would be rolled back", text, StringComparison.Ordinal);
        Assert.Contains("retry with usings=[\"System.Collections.Immutable\"]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("add: using", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WithAdd_LandsTheNewHelperInTheSameCompileGatedEdit()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = UnusedMethod,
            ["declaration"] = "public int Unused() => Doubled(21);",
            ["add"] = new[] { "private static int Doubled(int value) => value * 2;" },
            ["dryRun"] = true,
            ["verbose"] = true,
        });

        Assert.Contains("Doubled", text, StringComparison.Ordinal);
        Assert.Contains("errors=0 (+0)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("would be rolled back", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WithoutAdd_IsStillRolledBackForTheHelperThatDoesNotExistYet()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = UnusedMethod,
            ["declaration"] = "public int Unused() => Doubled(21);",
            ["dryRun"] = true,
        });

        Assert.Contains("would be rolled back", text, StringComparison.Ordinal);
        Assert.Contains("CS0103", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WithAdd_WritesBothMembersInOneEdit()
    {
        var before = await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken);
        var stamp = File.GetLastWriteTimeUtc(OrderServicePath);

        try
        {
            var text = await server.CallAsync("replace_symbol", new()
            {
                ["symbolId"] = UnusedMethod,
                ["declaration"] = "public int Unused() => Tripled(7);",
                ["add"] = new[] { "private static int Tripled(int value) => value * 3;" },
            });

            var after = await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken);

            Assert.Contains("OrderService.cs", text, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
            Assert.Contains("private static int Tripled(int value) => value * 3;", after, StringComparison.Ordinal);
            Assert.Contains("public int Unused() => Tripled(7);", after, StringComparison.Ordinal);
        }
        finally
        {
            await File.WriteAllTextAsync(OrderServicePath, before, TestContext.Current.CancellationToken);
            File.SetLastWriteTimeUtc(OrderServicePath, stamp);
        }
    }

    [Fact]
    public async Task ReplaceSymbol_WithAddAcrossTwoTypes_IsRefusedRatherThanGuessingTheContainer()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolIds"] = new[] { UnusedMethod, "M:Fixture.Trading.OrderBook.Clear" },
            ["declarations"] = new[] { "public int Unused() => 9;", "public void Clear() => bySymbol.Clear();" },
            ["add"] = new[] { "private static int Doubled(int value) => value * 2;" },
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("OrderService", text, StringComparison.Ordinal);
        Assert.Contains("OrderBook", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WithAddOnTheTypeItself_IsRefused()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "T:Fixture.Trading.Alpha.DuplicatedName",
            ["declaration"] = "public sealed class DuplicatedName;",
            ["add"] = new[] { "private static int Zero() => 0;" },
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("replaces that type itself", text, StringComparison.Ordinal);
        Assert.Contains("add_member", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WithAddOnAnEnumMember_IsRefusedNamingTheEnum()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "F:Fixture.Trading.OrderSide.Buy",
            ["declaration"] = "Buy",
            ["add"] = new[] { "private static int Zero() => 0;" },
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("the enum OrderSide", text, StringComparison.Ordinal);
        Assert.Contains("cannot take member declarations", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WithAnEmptyAdd_IsANoOpTheWayAnEmptyUsingsIs()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = UnusedMethod,
            ["declaration"] = "public int Unused() => 9;",
            ["add"] = Array.Empty<string>(),
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("dryRun", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WithAdd_RefusesAnEnumMemberTargetAndAppendsANestedTypeTargetToItsDeclaringClass()
    {
        const string Probe = "src/Fixture.Trading/NestedEnumProbe.cs";

        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["content"] = "namespace Fixture.Trading;\n\npublic sealed class NestedEnumProbe\n{\n    public enum Mode\n    {\n        Buy,\n        Sell,\n    }\n}\n",
            ["force"] = true,
        });

        try
        {
            var member = await server.CallAsync("replace_symbol", new()
            {
                ["symbolId"] = "F:Fixture.Trading.NestedEnumProbe.Mode.Buy",
                ["declaration"] = "Buy",
                ["add"] = new[] { "private static int Zero() => 0;" },
                ["dryRun"] = true,
            });

            var declared = await server.CallAsync("replace_symbol", new()
            {
                ["symbolId"] = "T:Fixture.Trading.NestedEnumProbe.Mode",
                ["declaration"] = "public enum Mode { Buy, Sell }",
                ["add"] = new[] { "private static int Zero() => 0;" },
                ["dryRun"] = true,
            });

            Assert.Contains("ERROR InvalidArgument", member, StringComparison.Ordinal);
            Assert.Contains("the enum Mode", member, StringComparison.Ordinal);
            Assert.DoesNotContain("NestedEnumProbe,", member, StringComparison.Ordinal);

            Assert.DoesNotContain("ERROR", declared, StringComparison.Ordinal);
            Assert.Contains("private static int Zero() => 0;", declared, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task ReplaceSymbol_RolledBackByASignatureChange_NamesTheDeclarationsThatCallIt()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)",
            ["declaration"] = "public bool Submit(Order order, bool force) => repository.Submit(order);",
        });

        Assert.Contains("ERROR CompileRegression", text, StringComparison.Ordinal);
        Assert.Contains("CS7036", text, StringComparison.Ordinal);
        Assert.Contains("send these callers in the same replace_symbol symbolIds/declarations batch:", text, StringComparison.Ordinal);
        Assert.Contains("OrderRouter.Retry(Order)", text, StringComparison.Ordinal);
        Assert.Contains("OrderRouter.Route(Order)", text, StringComparison.Ordinal);
        Assert.Contains("OrderService.SubmitTwice(Order)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_DryRunOfASignatureChange_NamesTheCallersItWouldBreak()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)",
            ["declaration"] = "public bool Submit(Order order, int attempt) => repository.Submit(order);",
            ["dryRun"] = true,
        });

        Assert.Contains("would be rolled back", text, StringComparison.Ordinal);
        Assert.Contains("send these callers in the same replace_symbol symbolIds/declarations batch:", text, StringComparison.Ordinal);
        Assert.Contains("OrderRouter.Route(Order)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WhenTheReplacementCarriesNoneOfTheAttributesItReplaced_NamesThemInsteadOfUnwiringSilently()
    {
        await using var solution = await TerseTempSolution.StartAsync(
            watch: false,
            TestContext.Current.CancellationToken,
            root => File.WriteAllTextAsync(
                Path.Combine(root, "src", "Fixture.Trading", "AuditProbe.cs"),
                "namespace Fixture.Trading;\n\npublic sealed class AuditProbe\n{\n    [System.Obsolete(\"probe\")]\n    public int Tally() => 7;\n}\n",
                TestContext.Current.CancellationToken));

        var dropped = await solution.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "AuditProbe.Tally",
            ["declaration"] = "public int Tally() => 7;",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", dropped, StringComparison.Ordinal);
        Assert.Contains("WARNING attributes dropped: System.Obsolete", dropped, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WhenTheReplacementKeepsItsAttributes_SaysNothingAboutThem()
    {
        await using var solution = await TerseTempSolution.StartAsync(
            watch: false,
            TestContext.Current.CancellationToken,
            root => File.WriteAllTextAsync(
                Path.Combine(root, "src", "Fixture.Trading", "AuditProbe.cs"),
                "namespace Fixture.Trading;\n\npublic sealed class AuditProbe\n{\n    [System.Obsolete(\"probe\")]\n    public int Tally() => 7;\n}\n",
                TestContext.Current.CancellationToken));

        var kept = await solution.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "AuditProbe.Tally",
            ["declaration"] = "[System.Obsolete(\"probe\")]\npublic int Tally() => 7;",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", kept, StringComparison.Ordinal);
        Assert.DoesNotContain("attributes dropped", kept, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WhenTheReplacementKeepsOneAttributeAndDropsAnother_NamesOnlyTheOneItDropped()
    {
        await using var solution = await TerseTempSolution.StartAsync(
            watch: false,
            TestContext.Current.CancellationToken,
            root => File.WriteAllTextAsync(
                Path.Combine(root, "src", "Fixture.Trading", "AuditProbe.cs"),
                "namespace Fixture.Trading;\n\npublic sealed class AuditProbe\n{\n    [System.Obsolete(\"probe\")]\n    [System.Diagnostics.Conditional(\"DEBUG\")]\n    public void Tally()\n    {\n    }\n}\n",
                TestContext.Current.CancellationToken));

        var text = await solution.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "AuditProbe.Tally",
            ["declaration"] = "[System.Obsolete(\"probe\")]\npublic void Tally()\n{\n}",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("WARNING attributes dropped: System.Diagnostics.Conditional", text, StringComparison.Ordinal);
        Assert.DoesNotContain("System.Obsolete,", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbolBody_OnAMemberWithNoBody_RefusesByKindInsteadOfBlamingTheBody()
    {
        var text = await server.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = "Fixture.Trading.OrderService.PendingCount",
            ["body"] = "{ return 1; }",
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("PropertyDeclaration", text, StringComparison.Ordinal);
        Assert.Contains("replace_symbol", text, StringComparison.Ordinal);
        Assert.DoesNotContain("did not parse", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbolBody_WithAnUnbalancedBrace_NamesTheOffsetTheParserStoppedAt()
    {
        var text = await server.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = UnusedMethod,
            ["body"] = "{ if (true) { return 1; } return 2;",
        });

        Assert.Contains("the body did not parse", text, StringComparison.Ordinal);
        Assert.Contains("at offset", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithDeclarationsArray_AppliesThemAsTheOneEditDeclarationAlreadyApplies()
    {
        var batched = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declarations"] = new[] { "public int Alpha() => 1;", "public int Beta() => Alpha() + 1;" },
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", batched, StringComparison.Ordinal);
        Assert.Contains("Alpha", batched, StringComparison.Ordinal);
        Assert.Contains("Beta", batched, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithBothDeclarationAndDeclarations_TakesDeclarationFirst()
    {
        var combined = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = "public int Head() => 0;",
            ["declarations"] = new[] { "public int Tail() => Head() + 1;" },
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", combined, StringComparison.Ordinal);
        Assert.Contains("Head", combined, StringComparison.Ordinal);
        Assert.Contains("Tail", combined, StringComparison.Ordinal);
        Assert.True(
            combined.IndexOf("Head", StringComparison.Ordinal) < combined.IndexOf("Tail", StringComparison.Ordinal),
            "declaration must be joined before declarations, but Tail preceded Head");
    }

    [Fact]
    public async Task AddMember_WithABlankDeclarationsEntry_RefusesItByIndexInsteadOfDroppingIt()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declarations"] = new[] { "public int Kept() => 1;", "   " },
            ["dryRun"] = true,
        });

        Assert.Contains("declarations[1] is blank", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Kept", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeleteSymbol_WithAllowErrors_AppliesADeleteTheGateWouldOtherwiseRollBack()
    {
        var gated = await server.CallAsync("delete_symbol", new()
        {
            ["symbolId"] = "Fixture.Trading.OrderService.Submit",
            ["force"] = true,
            ["dryRun"] = true,
        });

        var allowed = await server.CallAsync("delete_symbol", new()
        {
            ["symbolId"] = "Fixture.Trading.OrderService.Submit",
            ["force"] = true,
            ["allowErrors"] = true,
            ["dryRun"] = true,
        });

        Assert.Contains("rolled back", gated, StringComparison.Ordinal);
        Assert.DoesNotContain("rolled back", allowed, StringComparison.Ordinal);
    }

    private const string RegionTailSource = """
namespace Fixture.Trading;

public sealed class RegionTail
{
    private const int Seed = 3;

    public int Value() => Seed;

    #region Nested types

    private sealed class Listener
    {
        public int Depth() => 1;
    }

    #endregion
}

""";

    [Theory]
    [InlineData(null, null, "@@ -18,0 +18,2 @@")]
    [InlineData("position", "first", "@@ -5,0 +5,2 @@")]
    [InlineData("position", "afterFields", "@@ -7,0 +7,2 @@")]
    [InlineData("before", "Submit", "@@ -11,0 +11,2 @@")]
    [InlineData("after", "Submit", "@@ -13,0 +13,2 @@")]
    public async Task AddMember_WithAnAnchorOrASlot_PlacesTheMemberThereInsteadOfAppending(string? parameter, string? value, string expected)
    {
        var arguments = new Dictionary<string, object?>
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = "public int Placed() => 1;",
            ["dryRun"] = true,
        };

        if (parameter is not null)
            arguments[parameter] = value;

        var text = await server.CallAsync("add_member", arguments);

        Assert.Contains(expected, text, StringComparison.Ordinal);
        Assert.Contains("public int Placed() => 1;", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_ForATypeWhoseTailSitsInARegion_LandsAboveTheRegionInsteadOfInsideIt()
    {
        const string Probe = "src/Fixture.Trading/RegionTail.cs";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["force"] = true, ["content"] = RegionTailSource });

        try
        {
            var text = await server.CallAsync("add_member", new()
            {
                ["typeSymbolId"] = "T:Fixture.Trading.RegionTail",
                ["declaration"] = "private const int Extra = 4;",
                ["dryRun"] = true,
            });

            Assert.Contains("@@ -9,0 +9,2 @@", text, StringComparison.Ordinal);
            Assert.Contains("private const int Extra = 4;", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["force"] = true, ["delete"] = true });
        }
    }

    [Fact]
    public async Task AddMember_WithBothBeforeAndAfter_IsRefusedRatherThanPickingOne()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = "public int Placed() => 1;",
            ["before"] = "Submit",
            ["after"] = "Unused",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("one member cannot land in two places", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithAnAnchorBesideASlot_IsRefusedRatherThanIgnoringOne()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = "public int Placed() => 1;",
            ["before"] = "Submit",
            ["position"] = "first",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("different insertion points", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithASlotItDoesNotDeclare_NamesTheThreeItDoes()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = "public int Placed() => 1;",
            ["position"] = "sideways",
            ["dryRun"] = true,
        });

        Assert.Contains("position=sideways is not a slot this tool declares", text, StringComparison.Ordinal);
        Assert.Contains("position=afterFields", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithAnAnchorTheTypeDoesNotDeclare_NamesTheMembersItDoes()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = "public int Placed() => 1;",
            ["before"] = "NoSuchThing",
            ["dryRun"] = true,
        });

        Assert.Contains("before=NoSuchThing names no member of OrderService", text, StringComparison.Ordinal);
        Assert.Contains("Submit(Order)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithAPlacementBesideAPath_IsRefusedRatherThanDroppingThePlacement()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["path"] = "src/Fixture.Trading/OrderService.cs",
            ["declaration"] = "public sealed record PlacedRecord(int Value);",
            ["position"] = "first",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("no member list to place them in", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("T:Fixture.Trading.OrderService", "M:Fixture.Trading.OrderService.Unused~System.Int32", "@@ -15,0 +15,2 @@")]
    [InlineData("T:Fixture.Trading.Awkward", "M:Fixture.Trading.Awkward.Echo``1(``0)~``0", "@@ -18,0 +18,2 @@")]
    public async Task AddMember_WithADocumentationIdAsTheAnchor_PlacesItInsteadOfRefusingIt(string type, string anchor, string expected)
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = type,
            ["declaration"] = "public int Placed() => 1;",
            ["before"] = anchor,
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains(expected, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithAnAnchorNamingOverloadsThatSitApart_RefusesAndNamesSpellingsThatPlaceIt()
    {
        var refused = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.Scattered",
            ["declaration"] = "public int Placed() => 1;",
            ["before"] = "Pick",
            ["dryRun"] = true,
        });

        Assert.Contains("the insertion point is not decided", refused, StringComparison.Ordinal);
        Assert.Contains("Pick(string)", refused, StringComparison.Ordinal);

        var placed = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.Scattered",
            ["declaration"] = "public int Placed() => 1;",
            ["before"] = "Pick(string)",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", placed, StringComparison.Ordinal);
        Assert.Contains("Placed", placed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_FormatsOnlyTheInsertedNode_SoUnrelatedLinesStayOutOfTheDiff()
    {
        var text = await ProbedAsync(new()
        {
            ["typeSymbolId"] = "SpacingProbe",
            ["declaration"] = "public static int Doubled(int value) => value * 2;",
            ["dryRun"] = true,
        });

        Assert.Contains("+    public static int Doubled(int value) => value * 2;", text, StringComparison.Ordinal);
        Assert.DoesNotContain("(int)boxed", text, StringComparison.Ordinal);
        Assert.DoesNotContain("-    public static int Widened", text, StringComparison.Ordinal);
        Assert.DoesNotContain("-    public static int Narrowed", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_ToAFileWithANamespace_FormatsOnlyTheInsertedTypeAndNotTheWholeFile()
    {
        var text = await ProbedAsync(new()
        {
            ["path"] = SpacingProbe,
            ["declaration"] = "public sealed record Spacing(int Value);",
            ["dryRun"] = true,
        });

        Assert.Contains("+public sealed record Spacing(int Value);", text, StringComparison.Ordinal);
        Assert.DoesNotContain("(int)boxed", text, StringComparison.Ordinal);
        Assert.DoesNotContain("-    public static int Widened", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_IntroducingAComment_WarnsWithNoCheckedInPolicyAtAll()
    {
        var text = await ProbedAsync(new()
        {
            ["typeSymbolId"] = "SpacingProbe",
            ["declaration"] = "public static int Halved(int value)\n{\n    // halve it\n    return value / 2;\n}",
            ["dryRun"] = true,
        });

        Assert.Contains("WARNING policy", text, StringComparison.Ordinal);
        Assert.Contains("TERSE112", text, StringComparison.Ordinal);
        Assert.Contains("1 comment line(s) exceeds 0", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithNoComment_CarriesNoCommentPolicyWarning()
    {
        var text = await ProbedAsync(new()
        {
            ["typeSymbolId"] = "SpacingProbe",
            ["declaration"] = "public static int Quartered(int value) => value / 4;",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("TERSE112", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_IntroducingAnXmlDocComment_IsNotFlagged()
    {
        var text = await ProbedAsync(new()
        {
            ["typeSymbolId"] = "SpacingProbe",
            ["declaration"] = "/// <summary>Public API.</summary>\npublic static int Fifthed(int value) => value / 5;",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("TERSE112", text, StringComparison.Ordinal);
    }

    private const string SpacingProbe = "src/Fixture.Trading/SpacingProbe.cs";
    private const string SpacingProbeSource =
        "namespace Fixture.Trading;\n\npublic static class SpacingProbe\n{\n    public static int Widened(object boxed) => (int) boxed + 1;\n\n    public static int Narrowed(object boxed) => (int) boxed - 1;\n}\n";

    private async Task<string> ProbedAsync(Dictionary<string, object?> arguments)
    {
        await server.CallAsync("write_text", new()
        {
            ["path"] = SpacingProbe,
            ["content"] = SpacingProbeSource,
            ["force"] = true,
        });

        try
        {
            return await server.CallAsync("add_member", arguments);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = SpacingProbe, ["delete"] = true, ["force"] = true });
        }
    }

    [Theory]
    [InlineData("TailBare", "{0}\n{{\n    public int Seed() => 1;\n}}", null, "\n")]
    [InlineData("TailAnchored", "{0}\n{{\n    public int Seed() => 1;\n}}\n", "Seed", "\n")]
    [InlineData("TailSiblingBare", "{0}\n{{\n    public int Seed() => 1;\n}}\n\npublic sealed class {0}Sibling;", null, "\n")]
    [InlineData("TailLfMid", "{0}\n{{\n    public int Seed() => 1;\n\n    public int Next() => 2;\n}}", "Seed", "\n")]
    [InlineData("TailCrlfMid", "{0}\n{{\n    public int Seed() => 1;\n\n    public int Next() => 2;\n}}", "Seed", "\r\n")]
    public async Task AddMember_HoweverTheMemberLands_ChangesNoLineButTheOnesItInserts(string name, string shape, string? after, string ending)
    {
        var body = string.Format(CultureInfo.InvariantCulture, "namespace Fixture.Trading;\n\npublic sealed class " + shape, name);

        await using var solution = await TerseTempSolution.StartAsync(
            watch: false,
            TestContext.Current.CancellationToken,
            root => File.WriteAllTextAsync(
                Path.Combine(root, "src", "Fixture.Trading", name + ".cs"),
                Ended(body, ending),
                TestContext.Current.CancellationToken));

        var arguments = new Dictionary<string, object?>
        {
            ["typeSymbolId"] = name,
            ["declaration"] = "    private static int Extra => 2;",
            ["dryRun"] = true,
            ["verbose"] = true,
        };

        if (after is not null)
            arguments["after"] = after;

        var text = await solution.CallAsync("add_member", arguments);

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.True(text.Split("@@").Length / 2 is 1, text);
    }

    private static string Ended(string body, string ending) =>
        ending is "\n" ? body : body.Replace("\n", ending, StringComparison.Ordinal);

    [Fact]
    public async Task AddMember_OnAnInterfaceWithImplementations_NamesThemAndTheSanctionedSequence()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.IOrderRepository",
            ["declaration"] = "string Label { get; }",
        });

        Assert.StartsWith("ERROR CompileRegression", text, StringComparison.Ordinal);
        Assert.Contains("CS0535", text, StringComparison.Ordinal);
        Assert.Contains("the new member is declared in no implementation", text, StringComparison.Ordinal);
        Assert.Contains("InMemoryOrderRepository, NullOrderRepository", text, StringComparison.Ordinal);
        Assert.Contains("retryWith=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_OnAnInterfaceWithImplementations_NamesThemInTheDryRunPreviewToo()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.IOrderRepository",
            ["declaration"] = "string Caption { get; }",
            ["dryRun"] = true,
        });

        Assert.Contains("would be rolled back", text, StringComparison.Ordinal);
        Assert.Contains("the new member is declared in no implementation: InMemoryOrderRepository, NullOrderRepository", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WhoseParameterListDiffersOnlyInLayout_KeepsTheTargetsOwnLayout()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "OrderRouter.Route",
            ["declaration"] = "public bool Route(\n    Order order) => service.Submit(order) && order is not null;",
            ["dryRun"] = true,
        });

        Assert.Contains("+    public bool Route(Order order) => service.Submit(order) && order is not null;", text, StringComparison.Ordinal);
        Assert.DoesNotContain("+        Order order)", text, StringComparison.Ordinal);
        Assert.Contains("changedLines=1", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WhoseParameterListChangesMoreThanLayout_LandsTheSentList()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "OrderRouter.Route",
            ["declaration"] = "public bool Route(Order routed) => service.Submit(routed);",
            ["dryRun"] = true,
        });

        Assert.Contains("+    public bool Route(Order routed) => service.Submit(routed);", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeleteSymbol_WithSymbolIds_RemovesEveryMemberAsOneEdit()
    {
        var text = await server.CallAsync("delete_symbol", new()
        {
            ["symbolIds"] = new[] { "OrderService.Unused", "OrderService.NeverCalled" },
            ["dryRun"] = true,
            ["verbose"] = true,
        });

        Assert.Contains("1 files changed", text, StringComparison.Ordinal);
        Assert.Contains("-    public int Unused()", text, StringComparison.Ordinal);
        Assert.Contains("-    private int NeverCalled()", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeleteSymbol_WithSymbolIdsOneOfWhichIsStillReferenced_IsRefusedAndNamesIt()
    {
        var text = await server.CallAsync("delete_symbol", new()
        {
            ["symbolIds"] = new[] { "OrderService.Unused", "OrderService.Submit" },
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("'Submit' still has", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeleteSymbol_WithSymbolIdsWhereOneIsReferencedOnlyInsideAnother_DeletesBothAsOneEdit()
    {
        const string Probe = "src/Fixture.Trading/BatchDeleteProbe.cs";
        var path = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "BatchDeleteProbe.cs");

        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["content"] = "namespace Fixture.Trading;\n\npublic static class BatchDeleteProbe\n{\n    public static int Entry() => OnlyEntryCalls();\n\n    private static int OnlyEntryCalls() => 1;\n\n    public static int Kept() => 2;\n}\n",
            ["force"] = true,
        });

        try
        {
            var alone = await server.CallAsync("delete_symbol", new()
            {
                ["symbolIds"] = new[] { "BatchDeleteProbe.OnlyEntryCalls" },
                ["dryRun"] = true,
            });

            var batched = await server.CallAsync("delete_symbol", new()
            {
                ["symbolIds"] = new[] { "BatchDeleteProbe.OnlyEntryCalls", "BatchDeleteProbe.Entry" },
            });

            var remaining = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

            Assert.Contains("ERROR InvalidArgument", alone, StringComparison.Ordinal);
            Assert.Contains("'OnlyEntryCalls' still has 1 usages", alone, StringComparison.Ordinal);
            Assert.Contains($"\n  {Path.Combine("src", "Fixture.Trading", "BatchDeleteProbe.cs")}:5:34  BatchDeleteProbe.Entry", alone, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", batched, StringComparison.Ordinal);
            Assert.DoesNotContain("OnlyEntryCalls", remaining, StringComparison.Ordinal);
            Assert.DoesNotContain("Entry()", remaining, StringComparison.Ordinal);
            Assert.Contains("public static int Kept() => 2;", remaining, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task DeleteSymbol_WithSymbolIdsPairingAFieldWithTheOnlyPropertyThatReadsIt_DeletesBothAsOneEdit()
    {
        const string Probe = "src/Fixture.Trading/BatchFieldProbe.cs";
        var path = Path.Combine(TerseServerFixture.FixtureRoot, "src", "Fixture.Trading", "BatchFieldProbe.cs");

        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["content"] = "namespace Fixture.Trading;\n\npublic static class BatchFieldProbe\n{\n    private static int observedCount;\n\n    public static int ObservedCount => observedCount;\n\n    public static int Kept() => 2;\n}\n",
            ["force"] = true,
        });

        try
        {
            var alone = await server.CallAsync("delete_symbol", new()
            {
                ["symbolIds"] = new[] { "BatchFieldProbe.observedCount" },
                ["dryRun"] = true,
            });

            var batched = await server.CallAsync("delete_symbol", new()
            {
                ["symbolIds"] = new[] { "BatchFieldProbe.observedCount", "BatchFieldProbe.ObservedCount" },
            });

            var remaining = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

            Assert.Contains("'observedCount' still has 1 usages", alone, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", batched, StringComparison.Ordinal);
            Assert.DoesNotContain("observedCount", remaining, StringComparison.Ordinal);
            Assert.DoesNotContain("ObservedCount", remaining, StringComparison.Ordinal);
            Assert.Contains("public static int Kept() => 2;", remaining, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    private const string NestedInitializer = "public static object Probed()\n{\n    var map = new System.Collections.Generic.Dictionary<string, string[]>\n    {\n        [\"ids\"] = new[]\n        {\n            \"a\",\n            \"b\",\n        },\n        [\"flag\"] = new[] { \"c\" },\n    };\n\n    return map;\n}";

    [Fact]
    public async Task AddMember_WithANestedMultiLineInitializer_KeepsItsLayoutRelativeToTheMember()
    {
        var preview = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = NestedInitializer,
            ["dryRun"] = true,
        });

        Assert.Contains("+                \"a\",", preview, StringComparison.Ordinal);
        Assert.Contains("+            },", preview, StringComparison.Ordinal);
        Assert.Contains("+            [\"flag\"] = new[] { \"c\" },", preview, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_WithTypeSymbolIdsAndANestedMultiLineInitializer_KeepsItsLayoutRelativeToTheMember()
    {
        var preview = await server.CallAsync("add_member", new()
        {
            ["typeSymbolIds"] = new[] { "T:Fixture.Trading.OrderService" },
            ["declarations"] = new[] { NestedInitializer },
            ["dryRun"] = true,
        });

        Assert.Contains("+                \"a\",", preview, StringComparison.Ordinal);
        Assert.Contains("+            },", preview, StringComparison.Ordinal);
        Assert.Contains("+            [\"flag\"] = new[] { \"c\" },", preview, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_OnAPositionalRecordSentWithoutItsBody_NamesTheMembersItDrops()
    {
        var preview = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "T:Fixture.Trading.Tag",
            ["declaration"] = "public readonly record struct Tag(string Name);",
            ["dryRun"] = true,
        });

        Assert.Contains("WARNING this replace drops 1 member(s) the type declared: Tag.IsEmpty", preview, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_OnAPositionalRecordSentAsAHeaderAlone_KeepsTheBodyAndWarnsNothing()
    {
        var preview = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "T:Fixture.Trading.Tag",
            ["declaration"] = "[System.Serializable]\npublic readonly record struct Tag(string Name)",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", preview, StringComparison.Ordinal);
        Assert.Contains("+[System.Serializable]", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("-    public bool IsEmpty", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("drops", preview, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_RolledBackBecauseItDroppedMembers_NamesThemInTheRejection()
    {
        var before = await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken);

        var rejected = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = "public sealed class OrderService\n{\n    public bool SubmitTwice(Order order) => Submit(order) && Submit(order);\n}",
        });

        Assert.Contains("ERROR", rejected, StringComparison.Ordinal);
        Assert.Contains("WARNING this replace drops 6 member(s) the type declared: OrderService.repository, OrderService.#ctor(IOrderRepository), OrderService.PendingCount, OrderService.Submit(Order), OrderService.Unused(), OrderService.NeverCalled()", rejected, StringComparison.Ordinal);
        Assert.Equal(before, await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DeleteAndReplace_OnAPrimaryConstructor_AreRefusedNamingTheTypeInsteadOfEditingTheWholeType()
    {
        var deleted = await server.CallAsync("delete_symbol", new() { ["symbolId"] = "Scattered.#ctor", ["force"] = true, ["dryRun"] = true });
        var batched = await server.CallAsync("delete_symbol", new() { ["symbolIds"] = new[] { "Scattered.#ctor" }, ["force"] = true, ["dryRun"] = true });
        var replaced = await server.CallAsync("replace_symbol", new() { ["symbolId"] = "Scattered.#ctor", ["declaration"] = "public Scattered(int x) { }", ["dryRun"] = true });
        var batchReplaced = await server.CallAsync("replace_symbol", new() { ["symbolIds"] = new[] { "Scattered.#ctor" }, ["declarations"] = new[] { "public Scattered(int x) { }" }, ["dryRun"] = true });
        var body = await server.CallAsync("replace_symbol_body", new() { ["symbolId"] = "Scattered.#ctor", ["body"] = "{ }", ["dryRun"] = true });

        foreach (var text in (string[])[deleted, batched, replaced, batchReplaced, body])
        {
            Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
            Assert.Contains("primary constructor declared by the header of Scattered", text, StringComparison.Ordinal);
            Assert.Contains("replace_symbol symbolId=T:Fixture.Trading.Scattered", text, StringComparison.Ordinal);
            Assert.DoesNotContain("-public sealed class Scattered", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task DeleteSymbol_OnACompilerSynthesizedRecordMember_IsRefusedInsteadOfDeletingTheRecord()
    {
        var text = await server.CallAsync("delete_symbol", new() { ["symbolId"] = "Order.Deconstruct", ["force"] = true, ["dryRun"] = true });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("the compiler synthesizes it from the header of Order", text, StringComparison.Ordinal);
        Assert.DoesNotContain("-public sealed record Order", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_OnATypeWithAPrimaryConstructor_StillReHeadsItFromItsHeaderAlone()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "T:Fixture.Trading.Scattered",
            ["declaration"] = "public sealed class Scattered(int offset, int scale)",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("+public sealed class Scattered(int offset, int scale)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("-    public int Between() => offset;", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeleteSymbol_StillReferenced_NamesEachUsageByFileLineAndDeclaration()
    {
        const string Probe = "src/Fixture.Trading/UsageListProbe.cs";
        var file = Path.Combine("src", "Fixture.Trading", "UsageListProbe.cs");

        Assert.DoesNotContain("ERROR", await server.WriteNewAsync(new()
        {
            ["path"] = Probe,
            ["content"] = "namespace Fixture.Trading;\n\npublic static class UsageListProbe\n{\n    private static int Helper() => 1;\n    public static int A() => Helper();\n    public static int B() => Helper();\n    public static int C() => Helper();\n    public static int D() => Helper();\n    public static int E() => Helper();\n    public static int F() => Helper();\n    public static int G() => Helper();\n}\n",
            ["force"] = true,
        }), StringComparison.Ordinal);

        try
        {
            var text = await server.CallAsync("delete_symbol", new()
            {
                ["symbolId"] = "UsageListProbe.Helper",
                ["dryRun"] = true,
            });

            Assert.Contains("ERROR InvalidArgument: 'Helper' still has 7 usages", text, StringComparison.Ordinal);
            Assert.Contains($"\n  {file}:6:30  UsageListProbe.A", text, StringComparison.Ordinal);
            Assert.Contains($"\n  {file}:10:30  UsageListProbe.E", text, StringComparison.Ordinal);
            Assert.DoesNotContain($"{file}:11:30", text, StringComparison.Ordinal);
            Assert.Contains("\n  +2 more - find_usages lists them all", text, StringComparison.Ordinal);
            Assert.Contains("remedy: remove the usages first, or pass force=true", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task DeleteSymbol_OfAFilesOnlyTypes_DeletesTheFileAndSaysSo()
    {
        const string Probe = "src/Fixture.Trading/TerseLonelyProbe.cs";
        var path = Path.Combine(Path.GetDirectoryName(OrderServicePath)!, "TerseLonelyProbe.cs");
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "using System;\n\nnamespace Fixture.Trading;\n\npublic sealed class TerseLonelyProbe\n{\n}\n\npublic sealed class TerseLonelyProbeTwin\n{\n}\n", ["force"] = true });
        try
        {
            var text = await server.CallAsync("delete_symbol", new() { ["symbolIds"] = new[] { "T:Fixture.Trading.TerseLonelyProbe", "T:Fixture.Trading.TerseLonelyProbeTwin" } });

            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
            Assert.Contains("deleted  " + Probe.Replace('/', Path.DirectorySeparatorChar) + " - it declared nothing but what this call deleted", text, StringComparison.Ordinal);
            Assert.DoesNotContain("no change", text, StringComparison.Ordinal);
            Assert.False(File.Exists(path));
        }
        finally
        {
            if (File.Exists(path))
                await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task DeleteSymbol_OfOneOfAFilesTwoTypes_KeepsTheFile()
    {
        const string Probe = "src/Fixture.Trading/TerseKeptProbe.cs";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "namespace Fixture.Trading;\n\npublic sealed class TerseKeptProbe\n{\n}\n\npublic sealed class TerseKeptProbeTwin\n{\n}\n", ["force"] = true });
        try
        {
            var text = await server.CallAsync("delete_symbol", new() { ["symbolId"] = "T:Fixture.Trading.TerseKeptProbe", ["dryRun"] = true });

            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
            Assert.DoesNotContain("delete  ", text, StringComparison.Ordinal);
            Assert.Contains("TerseKeptProbeTwin", await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true }), StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Theory]
    [InlineData("namespace Fixture.Trading;\n\npublic sealed class TerseGuardedProbe\n{\n}\n\n#if TERSE_NEVER_DEFINED\npublic sealed class TerseHiddenProbe\n{\n}\n#endif\n")]
    [InlineData("global using System.Text;\n\nnamespace Fixture.Trading;\n\npublic sealed class TerseGuardedProbe\n{\n}\n")]
    public async Task DeleteSymbol_OfAFilesOnlyVisibleType_KeepsAFileThatStillCarriesDisabledCodeOrAGlobalUsing(string content)
    {
        const string Probe = "src/Fixture.Trading/TerseGuardedProbe.cs";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = content, ["force"] = true });
        try
        {
            var text = await server.CallAsync("delete_symbol", new() { ["symbolId"] = "T:Fixture.Trading.TerseGuardedProbe", ["dryRun"] = true });

            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
            Assert.DoesNotContain("delete  ", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task DeleteSymbol_OfAFilesOnlyTypeAsADryRun_SaysItWouldDeleteTheFileAndLeavesIt()
    {
        const string Probe = "src/Fixture.Trading/TerseDryLonelyProbe.cs";
        var path = Path.Combine(Path.GetDirectoryName(OrderServicePath)!, "TerseDryLonelyProbe.cs");
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "namespace Fixture.Trading;\n\npublic sealed class TerseDryLonelyProbe\n{\n}\n", ["force"] = true });
        try
        {
            var text = await server.CallAsync("delete_symbol", new() { ["symbolId"] = "T:Fixture.Trading.TerseDryLonelyProbe", ["dryRun"] = true });

            Assert.Contains("would delete  " + Probe.Replace('/', Path.DirectorySeparatorChar), text, StringComparison.Ordinal);
            Assert.True(File.Exists(path));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Theory]
    [InlineData("replace_symbol", "declaration", "public bool Submit(Order order) => repository.Submit(order) && order is not null;")]
    [InlineData("replace_symbol_body", "body", "=> repository.Submit(order) && order is not null")]
    public async Task ReplaceSymbol_WithAPathHint_ResolvesAnAmbiguousNameInsideThatFile(string tool, string payload, string text)
    {
        var unhinted = await server.CallAsync(tool, new() { ["symbol"] = "Submit", [payload] = text, ["dryRun"] = true });
        var hinted = await server.CallAsync(tool, new() { ["symbol"] = "Submit", ["path"] = "src/Fixture.Trading/OrderService.cs", [payload] = text, ["dryRun"] = true });

        Assert.Contains("AmbiguousSymbol", unhinted, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", hinted, StringComparison.Ordinal);
        Assert.Contains("+    public bool Submit(Order order) => repository.Submit(order) && order is not null;", hinted, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WithAPathHintBesideSymbolIds_ResolvesEveryShortNameInsideThatFile()
    {
        const string Submit = "public bool Submit(Order order) => repository.Submit(order) && order is not null;";
        const string Unused = "public int Unused() => 8;";

        var preview = await server.CallAsync("replace_symbol", new()
        {
            ["symbolIds"] = new[] { "Submit", "Unused" },
            ["declarations"] = new[] { Submit, Unused },
            ["path"] = "src/Fixture.Trading/OrderService.cs",
            ["dryRun"] = true,
        });

        Assert.Contains("+    " + Submit, preview, StringComparison.Ordinal);
        Assert.Contains("+    " + Unused, preview, StringComparison.Ordinal);

        var replayed = await server.CallAsync("replace_symbol", new() { ["retryWith"] = PreviewToken(preview), ["dryRun"] = true });

        Assert.Contains("+    " + Submit, replayed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_AppendingBesideAPathTheTokenDoesNotHold_IsRefused()
    {
        var preview = await server.CallAsync("replace_symbol", new() { ["symbolId"] = "OrderService.Unused", ["declaration"] = "public int Unused() => 8;", ["dryRun"] = true });

        var refused = await server.CallAsync("replace_symbol", new()
        {
            ["retryWith"] = PreviewToken(preview),
            ["append"] = true,
            ["symbolIds"] = new[] { "Submit" },
            ["declarations"] = new[] { "public bool Submit(Order order) => repository.Submit(order);" },
            ["path"] = "src/Fixture.Trading/OrderService.cs",
            ["dryRun"] = true,
        });

        Assert.Contains("path= beside append=true would resolve the names the token holds in another file", refused, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_RetriedAfterTwentyNewerTokens_StillReplaysTheHeldDeclaration()
    {
        var preview = await server.CallAsync("replace_symbol", new() { ["symbolId"] = "OrderService.Unused", ["declaration"] = "public int Unused() => 8;", ["dryRun"] = true });

        for (var index = 0; index < 20; index++)
        {
            var refused = await server.CallAsync("replace_symbol", new() { ["symbolId"] = "OrderService.Absent", ["declaration"] = "public int Absent() => 8;", ["dryRun"] = true });

            Assert.Contains("retryWith=r", refused, StringComparison.Ordinal);
        }

        var replayed = await server.CallAsync("replace_symbol", new() { ["retryWith"] = PreviewToken(preview), ["dryRun"] = true });

        Assert.Contains("+    public int Unused() => 8;", replayed, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("private const string RestartNotice =\n        \"x\";", "+        \"x\";")]
    [InlineData("private const string RestartNotice =\n    \"x\";", "+        \"x\";")]
    [InlineData("public static string Render() => string.Concat(\n    \"a\",\n    \"b\");", "+        \"a\",")]
    public async Task AddMember_WithAMultiLineDeclaration_IndentsItsContinuationLinesOnce(string declaration, string continuation)
    {
        var preview = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = declaration,
            ["position"] = "first",
            ["dryRun"] = true,
        });

        Assert.Contains(continuation, preview, StringComparison.Ordinal);
        Assert.DoesNotContain("+            ", preview, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public OrderService(\n        IOrderRepository orders)\n    {\n        repository = orders;\n    }")]
    [InlineData("public OrderService(\n    IOrderRepository orders)\n{\n    repository = orders;\n}")]
    public async Task ReplaceSymbol_WithAMultiLineConstructorInEitherFrame_LandsTheParametersOneLevelDeep(string declaration)
    {
        var preview = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.#ctor(Fixture.Trading.IOrderRepository)",
            ["declaration"] = declaration,
            ["dryRun"] = true,
        });

        Assert.Contains("+    public OrderService(\n+        IOrderRepository orders)\n+    {\n+        repository = orders;\n+    }", preview.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[System.ComponentModel.Description(\"register\")]\n    public static ServiceBag Register(ServiceBag services) => new System.Func<ServiceBag, ServiceBag>(\n        bag =>\n        {\n            return bag.AddSingleton<IOrderRepository, InMemoryOrderRepository>();\n        })(services);")]
    [InlineData("[System.ComponentModel.Description(\"register\")]\npublic static ServiceBag Register(ServiceBag services) => new System.Func<ServiceBag, ServiceBag>(\n    bag =>\n    {\n        return bag.AddSingleton<IOrderRepository, InMemoryOrderRepository>();\n    })(services);")]
    [InlineData("public static ServiceBag Register(ServiceBag services) => new System.Func<ServiceBag, ServiceBag>(\n        bag =>\n        {\n            return bag.AddSingleton<IOrderRepository, InMemoryOrderRepository>();\n        })(services);")]
    [InlineData("public static ServiceBag Register(ServiceBag services) => new System.Func<ServiceBag, ServiceBag>(\n    bag =>\n    {\n        return bag.AddSingleton<IOrderRepository, InMemoryOrderRepository>();\n    })(services);")]
    public async Task ReplaceSymbol_WithAnExpressionBodiedMemberWhoseBodyIsALambdaBlock_KeepsTheLambdaOneLevelDeepInEitherFrame(string declaration)
    {
        var preview = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "Fixture.Trading.Composition.Register",
            ["declaration"] = declaration,
            ["dryRun"] = true,
        });

        Assert.Contains("+    public static ServiceBag Register(ServiceBag services) => new System.Func<ServiceBag, ServiceBag>(\n+        bag =>\n+        {\n+            return bag.AddSingleton<IOrderRepository, InMemoryOrderRepository>();\n+        })(services);", preview.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_OnACsFileNoProjectCompiles_IsStillRefusedWithoutForce()
    {
        var text = await server.CallAsync("edit_text", new()
        {
            ["path"] = "tests/Fixture.Trading.Tests/DeliberateOutcomesTests.cs",
            ["oldText"] = "namespace",
            ["newText"] = "namespace",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("is a C# file no loaded project compiles", text, StringComparison.Ordinal);
        Assert.Contains("pass force=true to edit it as plain text", text, StringComparison.Ordinal);
        Assert.Contains("load_workspace the solution whose project compiles it", text, StringComparison.Ordinal);
        Assert.DoesNotContain("use replace_symbol_body, replace_symbol, add_member or rename_symbol", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("symbolId")]
    [InlineData("symbolIds")]
    public async Task DeleteSymbol_OfAMemberGuardedByIf_KeepsTheIfBesideItsEndif(string parameter)
    {
        const string Probe = "src/Fixture.Trading/TerseDirectiveProbe.cs";
        var path = Path.Combine(Path.GetDirectoryName(OrderServicePath)!, "TerseDirectiveProbe.cs");
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "namespace Fixture.Trading;\n\npublic sealed class TerseDirectiveProbe\n{\n    public int Kept() => 1;\n\n#if !TERSE_NEVER_DEFINED\n    public int Guarded() => 2;\n#endif\n}\n", ["force"] = true });
        try
        {
            object target = parameter is "symbolId" ? "TerseDirectiveProbe.Guarded" : new[] { "TerseDirectiveProbe.Guarded" };
            var text = await server.CallAsync("delete_symbol", new() { [parameter] = target });
            var after = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Guarded", after, StringComparison.Ordinal);
            Assert.Contains("Kept", after, StringComparison.Ordinal);
            Assert.Contains("#if !TERSE_NEVER_DEFINED", after, StringComparison.Ordinal);
            Assert.Contains("#endif", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task AddMember_OfAFieldNothingUsesYetUnderWarningsAsErrors_LandsPendingAndItsUserLandsInTheNextCall()
    {
        var props = Path.Combine(TerseServerFixture.FixtureRoot, "Directory.Build.props");
        var solution = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx");
        var propsBefore = await File.ReadAllTextAsync(props, TestContext.Current.CancellationToken);
        var propsStamp = File.GetLastWriteTimeUtc(props);
        var before = await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken);
        var stamp = File.GetLastWriteTimeUtc(OrderServicePath);

        try
        {
            await File.WriteAllTextAsync(props, propsBefore.Replace("</PropertyGroup>", "  <WarningsAsErrors>CS0169</WarningsAsErrors>\n  </PropertyGroup>", StringComparison.Ordinal), TestContext.Current.CancellationToken);
            await server.CallAsync("load_workspace", new() { ["path"] = solution, ["reload"] = true });

            var field = await server.CallAsync("add_member", new() { ["typeSymbolId"] = "T:Fixture.Trading.OrderService", ["declaration"] = "private int terseProbeCount;", ["position"] = "afterFields" });
            var user = await server.CallAsync("add_member", new() { ["typeSymbolId"] = "T:Fixture.Trading.OrderService", ["declaration"] = "public int TerseProbeBump() => ++terseProbeCount;" });
            var after = await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken);

            Assert.Contains("PENDING 1 field(s)", field, StringComparison.Ordinal);
            Assert.Contains("CS0169", field, StringComparison.Ordinal);
            Assert.Contains("'OrderService.terseProbeCount'", field, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", field, StringComparison.Ordinal);
            Assert.DoesNotContain("PENDING", user, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", user, StringComparison.Ordinal);
            Assert.Contains("private int terseProbeCount;", after, StringComparison.Ordinal);
            Assert.Contains("public int TerseProbeBump() => ++terseProbeCount;", after, StringComparison.Ordinal);
        }
        finally
        {
            await File.WriteAllTextAsync(OrderServicePath, before, TestContext.Current.CancellationToken);
            File.SetLastWriteTimeUtc(OrderServicePath, stamp);
            await File.WriteAllTextAsync(props, propsBefore, TestContext.Current.CancellationToken);
            File.SetLastWriteTimeUtc(props, propsStamp);
            await server.CallAsync("load_workspace", new() { ["path"] = solution, ["reload"] = true });
        }
    }

    private static string PreviewToken(string preview)
    {
        var line = preview.Split('\n').Select(entry => entry.TrimEnd('\r')).Single(entry => entry.StartsWith("retryWith=r", StringComparison.Ordinal));

        Assert.EndsWith(" applies this preview", line, StringComparison.Ordinal);

        return line["retryWith=".Length..line.IndexOf(' ', StringComparison.Ordinal)];
    }

    [Fact]
    public async Task ReplaceSymbolBody_ADryRunThatWouldLand_HoldsItSoTheTokenAppliesThePreview()
    {
        var stamp = File.GetLastWriteTimeUtc(OrderServicePath);

        try
        {
            var preview = await server.CallAsync("replace_symbol_body", new()
            {
                ["symbolId"] = "OrderService.Submit",
                ["body"] = "=> order is not null && repository.Submit(order)",
                ["dryRun"] = true,
            });
            var token = PreviewToken(preview);

            Assert.DoesNotContain("order is not null", await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);

            var applied = await server.CallAsync("replace_symbol_body", new() { ["retryWith"] = token });

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Contains("=> order is not null && repository.Submit(order);", await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("replace_symbol_body", new() { ["symbolId"] = "OrderService.Submit", ["body"] = "=> repository.Submit(order)" });
            File.SetLastWriteTimeUtc(OrderServicePath, stamp);
        }
    }

    [Fact]
    public async Task ReplaceSymbol_ADryRunOfABatchThatWouldLand_HoldsItSoTheTokenAppliesThePreview()
    {
        var before = await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken);
        var stamp = File.GetLastWriteTimeUtc(OrderServicePath);

        try
        {
            var preview = await server.CallAsync("replace_symbol", new()
            {
                ["symbolIds"] = new[] { "OrderService.Submit" },
                ["declarations"] = new[] { "public bool Submit(Order order) => Accepted(order) && repository.Submit(order);" },
                ["add"] = new[] { "private static bool Accepted(Order order) => order is not null;" },
                ["dryRun"] = true,
            });
            var token = PreviewToken(preview);

            Assert.DoesNotContain("Accepted(order)", await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);

            var applied = await server.CallAsync("replace_symbol", new() { ["retryWith"] = token });
            var text = await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken);

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Contains("=> Accepted(order) && repository.Submit(order);", text, StringComparison.Ordinal);
            Assert.Contains("private static bool Accepted(Order order) => order is not null;", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = OrderServicePath, ["content"] = before, ["overwrite"] = true });
            File.SetLastWriteTimeUtc(OrderServicePath, stamp);
        }
    }

    [Fact]
    public async Task AddMember_ADryRunThatWouldLand_HoldsItSoTheTokenAppliesThePreviewAtItsPlacement()
    {
        var before = await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken);
        var stamp = File.GetLastWriteTimeUtc(OrderServicePath);

        try
        {
            var preview = await server.CallAsync("add_member", new()
            {
                ["typeSymbolId"] = "OrderService",
                ["declaration"] = "public int PreviewProbe() => 1;",
                ["position"] = "first",
                ["dryRun"] = true,
            });
            var token = PreviewToken(preview);

            Assert.DoesNotContain("PreviewProbe", await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);

            var applied = await server.CallAsync("add_member", new() { ["retryWith"] = token });
            var text = await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken);

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.True(
                text.IndexOf("PreviewProbe", StringComparison.Ordinal) is > 0 and var probe && probe < text.IndexOf("public bool Submit", StringComparison.Ordinal),
                "the replay did not land the member where the preview placed it: " + text);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = OrderServicePath, ["content"] = before, ["overwrite"] = true });
            File.SetLastWriteTimeUtc(OrderServicePath, stamp);
        }
    }

    [Fact]
    public async Task ReplaceSymbolBody_ADryRunThatWouldBeRolledBack_HoldsItSoTheReplayLandsOnceTheCalleeDoes()
    {
        var stamp = File.GetLastWriteTimeUtc(OrderServicePath);

        try
        {
            var preview = await server.CallAsync("replace_symbol_body", new()
            {
                ["symbolId"] = "OrderService.Submit",
                ["body"] = "=> NoSuchHelper(order)",
                ["dryRun"] = true,
            });
            var last = preview.Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1].TrimEnd('\r');
            var token = last["retryWith=".Length..];

            Assert.Contains("would be rolled back as issued", preview, StringComparison.Ordinal);
            Assert.Matches(@"^retryWith=r\d+$", last);

            var early = await server.CallAsync("replace_symbol_body", new() { ["retryWith"] = token });

            Assert.Contains("ERROR CompileRegression", early, StringComparison.Ordinal);
            Assert.DoesNotContain("NoSuchHelper", await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);

            await server.CallAsync("add_member", new() { ["typeSymbolId"] = "OrderService", ["declaration"] = "private bool NoSuchHelper(Order order) => repository.Submit(order);" });
            var applied = await server.CallAsync("replace_symbol_body", new() { ["retryWith"] = token });

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Contains("=> NoSuchHelper(order);", await File.ReadAllTextAsync(OrderServicePath, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("replace_symbol_body", new() { ["symbolId"] = "OrderService.Submit", ["body"] = "=> repository.Submit(order)" });
            await server.CallAsync("delete_symbol", new() { ["symbolId"] = "OrderService.NoSuchHelper" });
            File.SetLastWriteTimeUtc(OrderServicePath, stamp);
        }
    }

    [Fact]
    public async Task DeleteSymbol_DryRunOfAWholeType_AnswersOneLinePerFileWithoutTheDeletedTextUnlessVerbose()
    {
        const string Probe = "src/Fixture.Trading/TerseWithheldProbe.cs";
        await server.WriteNewAsync(new() { ["path"] = Probe, ["content"] = "namespace Fixture.Trading;\n\npublic sealed class TerseWithheldProbe\n{\n    public int First() => 1;\n\n    public int Second() => 2;\n}\n\npublic sealed class TerseWithheldProbeTwin\n{\n}\n", ["force"] = true });
        try
        {
            var dry = await server.CallAsync("delete_symbol", new() { ["symbolId"] = "T:Fixture.Trading.TerseWithheldProbe", ["dryRun"] = true });
            var verbose = await server.CallAsync("delete_symbol", new() { ["symbolId"] = "T:Fixture.Trading.TerseWithheldProbe", ["dryRun"] = true, ["verbose"] = true });

            Assert.Contains("dryRun - the deleted text is withheld; verbose=true shows the diff", dry, StringComparison.Ordinal);
            Assert.Contains(Probe.Replace('/', Path.DirectorySeparatorChar) + "  changedLines=", dry, StringComparison.Ordinal);
            Assert.DoesNotContain("public int First() => 1;", dry, StringComparison.Ordinal);
            Assert.DoesNotContain("@@", dry, StringComparison.Ordinal);
            Assert.Contains("-    public int First() => 1;", verbose, StringComparison.Ordinal);
            Assert.Contains("@@", verbose, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task DeleteSymbol_DryRunThatWouldBreakTheBuild_StillNamesTheErrorsWithoutTheDeletedText()
    {
        var text = await server.CallAsync("delete_symbol", new() { ["symbolId"] = "T:Fixture.Trading.OrderService", ["force"] = true, ["dryRun"] = true });

        Assert.Contains("would be rolled back", text, StringComparison.Ordinal);
        Assert.DoesNotContain("@@", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_AppendingATargetOfAnotherType_KeepsTheHeldAddOnTheHeldContainer()
    {
        var preview = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "OrderService.Unused",
            ["declaration"] = "public int Unused() => UnusedSeed();",
            ["add"] = new[] { "private static int UnusedSeed() => 7;" },
            ["dryRun"] = true,
        });

        var appended = await server.CallAsync("replace_symbol", new()
        {
            ["retryWith"] = PreviewToken(preview),
            ["append"] = true,
            ["symbolIds"] = new[] { "OrderBook.SymbolCount" },
            ["declarations"] = new[] { "public int SymbolCount => bySymbol.Count + 0;" },
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", appended, StringComparison.Ordinal);
        Assert.Contains("bySymbol.Count + 0", appended, StringComparison.Ordinal);
        Assert.Contains("applies this preview", appended, StringComparison.Ordinal);
        var section = appended.Split("--- ", StringSplitOptions.None).Single(part => part.Contains("UnusedSeed() => 7", StringComparison.Ordinal));
        Assert.Contains("OrderService.cs", section, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_ADryRunThatWouldBeRolledBack_HoldsItSoAppendLandsItWithItsCallers()
    {
        var preview = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "Reconciler.Reconcile(Order)",
            ["declaration"] = "public int Reconcile(Order order, bool strict) => strict && order.Volume > 0 ? 1 : 0;",
            ["dryRun"] = true,
        });

        Assert.Contains("would be rolled back", preview, StringComparison.Ordinal);
        Assert.DoesNotContain("applies this preview", preview, StringComparison.Ordinal);
        var token = preview.Split('\n').Select(line => line.TrimEnd('\r')).Single(line => line.StartsWith("retryWith=r", StringComparison.Ordinal))["retryWith=".Length..];

        var landed = await server.CallAsync("replace_symbol", new()
        {
            ["retryWith"] = token,
            ["append"] = true,
            ["symbolIds"] = new[] { "Reconcile(Dictionary<string,int>, Order)" },
            ["declarations"] = new[] { "public int Reconcile(Dictionary<string, int> pending, Order order) => pending.Count + Reconcile(order, true);" },
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("would be rolled back", landed, StringComparison.Ordinal);
        Assert.Contains("Reconcile(order, true)", landed, StringComparison.Ordinal);
        Assert.Contains("applies this preview", landed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_ADryRunThatWouldBeRolledBack_HoldsItSoReplaceSymbolAppendLandsIt()
    {
        var preview = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "OrderService",
            ["declaration"] = "public int DoubledProbe() => Unused() * ProbeFactor;",
            ["dryRun"] = true,
        });

        Assert.Contains("would be rolled back", preview, StringComparison.Ordinal);
        var token = preview.Split('\n').Select(line => line.TrimEnd('\r')).Single(line => line.StartsWith("retryWith=r", StringComparison.Ordinal))["retryWith=".Length..];

        var landed = await server.CallAsync("replace_symbol", new()
        {
            ["retryWith"] = token,
            ["append"] = true,
            ["symbolIds"] = new[] { "OrderService.Unused" },
            ["declarations"] = new[] { "public int Unused() => 7;" },
            ["add"] = new[] { "private const int ProbeFactor = 2;" },
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", landed, StringComparison.Ordinal);
        Assert.DoesNotContain("would be rolled back", landed, StringComparison.Ordinal);
        Assert.Contains("DoubledProbe()", landed, StringComparison.Ordinal);
        Assert.Contains("ProbeFactor = 2", landed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_ABatchRefusedForAnAnchorOneTypeLacks_HoldsItWithoutThePlacementSoTheTokenAloneLands()
    {
        var refused = await server.CallAsync("add_member", new()
        {
            ["typeSymbolIds"] = new[] { "OrderBook", "OrderService" },
            ["declarations"] = new[] { "public int BookProbe() => 1;", "public int ServiceProbe() => 2;" },
            ["after"] = "SubmitTwice",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR InvalidArgument", refused, StringComparison.Ordinal);
        Assert.Contains("after=SubmitTwice names no member of OrderBook", refused, StringComparison.Ordinal);
        Assert.Contains("WITHOUT the placement", refused, StringComparison.Ordinal);
        var token = refused.Split('\n').Select(line => line.TrimEnd('\r')).Single(line => line.StartsWith("retryWith=r", StringComparison.Ordinal))["retryWith=".Length..];

        var replayed = await server.CallAsync("add_member", new() { ["retryWith"] = token, ["dryRun"] = true });

        Assert.DoesNotContain("ERROR", replayed, StringComparison.Ordinal);
        Assert.Contains("BookProbe", replayed, StringComparison.Ordinal);
        Assert.Contains("ServiceProbe", replayed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_HoldingASpanAcrossAnAwait_IsRolledBackForTheErrorOnlyTheBuildReports()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = "public async Task<int> SpanAcrossAwaitAsync()\n{\n    ReadOnlySpan<byte> bytes = stackalloc byte[1];\n    await Task.Yield();\n    return bytes.Length;\n}",
            ["dryRun"] = true,
        });

        Assert.Contains("would be rolled back", text, StringComparison.Ordinal);
        Assert.Contains("CS4007", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_HoldingARefLocalAcrossAnAwait_IsRolledBackThoughNoRefStructIsInvolved()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = "public async Task<int> RefLocalAcrossAwaitAsync()\n{\n    var numbers = new int[1];\n    ref int first = ref numbers[0];\n    await Task.Yield();\n    return first;\n}",
            ["dryRun"] = true,
        });

        Assert.Contains("would be rolled back", text, StringComparison.Ordinal);
        Assert.Contains("CS9217", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_AwaitingInsideARefReturningCallsExpression_IsRolledBackThoughNoRefStructIsInvolved()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = "private static int[] probeNumbers = new int[1];\nprivate static ref int ProbeFirst() => ref probeNumbers[0];\npublic async Task ProbeRefReturnAcrossAwaitAsync()\n{\n    ProbeFirst() += await Task.FromResult(1);\n}",
            ["dryRun"] = true,
        });

        Assert.Contains("would be rolled back", text, StringComparison.Ordinal);
        Assert.Contains("CS8178", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_UsingASpanOnlyAfterItsAwait_StillLandsWithNoNewError()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = "public async Task<int> SpanAfterAwaitAsync()\n{\n    await Task.Yield();\n    ReadOnlySpan<byte> bytes = stackalloc byte[1];\n    return bytes.Length;\n}",
            ["dryRun"] = true,
        });

        Assert.Contains("errors=0 (+0)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("would be rolled back", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbolBody_CallingAHelperNothingDeclaresYet_NamesReplaceSymbolWithAdd()
    {
        var text = await server.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = UnusedMethod,
            ["body"] = "=> NotWrittenYetHelper();",
            ["dryRun"] = true,
        });

        Assert.Contains("would be rolled back", text, StringComparison.Ordinal);
        Assert.Contains("the edit uses NotWrittenYetHelper, which nothing in scope declares", text, StringComparison.Ordinal);
        Assert.Contains("replace_symbol symbolId=\"<this member>\" declaration=\"<the whole member>\" add=[\"<its declaration>\"]", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_CallingAHelperNothingDeclaresYet_NamesAddBesideTheRetryToken()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = UnusedMethod,
            ["declaration"] = "public int Unused() => Doubled(21);",
            ["dryRun"] = true,
        });

        Assert.Contains("the edit uses Doubled, which nothing in scope declares", text, StringComparison.Ordinal);
        Assert.Contains("retry with the retryWith token below plus add=[\"<its declaration>\"]", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WriteText_ANewFileUsingAMemberAnExistingTypeLacks_NamesTheAllowErrorsThenAddMemberSequence()
    {
        var text = await server.CallAsync("write_text", new()
        {
            ["path"] = "src/Fixture.Trading/PendingProbe.cs",
            ["content"] = "namespace Fixture.Trading;\n\npublic static class PendingProbe\n{\n    public static int Read() => OrderService.NotYetDeclared;\n}\n",
            ["force"] = true,
            ["dryRun"] = true,
        });

        Assert.Contains("would be rolled back", text, StringComparison.Ordinal);
        Assert.Contains("the edit uses OrderService.NotYetDeclared, which nothing declares", text, StringComparison.Ordinal);
        Assert.Contains("retry with allowErrors=true beside the token first, then add_member it: its gate sees both", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMember_UsingATypeANewFileWillDeclare_NamesTheWriteTextSequence()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "Fixture.Trading.OrderService",
            ["declaration"] = "public PendingProbe Probe() => new();",
        });

        Assert.Contains("ERROR CompileRegression", text, StringComparison.Ordinal);
        Assert.Contains("the edit uses PendingProbe, which nothing declares - a typo is fixed in the edit; a type a new file declares: write_text it first with force=true", text, StringComparison.Ordinal);
        Assert.Contains("retry with allowErrors=true beside the token first, then write_text it", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbolBody_InAMemberThatAlreadyHoldsASpanAcrossAnAwait_IsNotBlamedForTheErrorItFound()
    {
        const string Broken = "namespace Fixture.Trading;\n\npublic sealed class AlreadyBroken\n{\n    public async Task<int> HoldAsync()\n    {\n        ReadOnlySpan<byte> bytes = stackalloc byte[1];\n        await Task.Yield();\n        return bytes.Length;\n    }\n}\n";
        await using var solution = await TerseTempSolution.StartAsync(
            watch: false,
            TestContext.Current.CancellationToken,
            root => File.WriteAllTextAsync(Path.Combine(root, "src", "Fixture.Trading", "AlreadyBroken.cs"), Broken, TestContext.Current.CancellationToken));

        var edited = await solution.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = "Fixture.Trading.AlreadyBroken.HoldAsync",
            ["body"] = "{\n    ReadOnlySpan<byte> bytes = stackalloc byte[2];\n    await Task.Yield();\n    return bytes.Length;\n}",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("would be rolled back", edited, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", edited, StringComparison.Ordinal);
    }
}

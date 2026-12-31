
namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class NavigationToolsE2ETests(TerseServerFixture server)
{
    [Fact]
    public async Task ToolsList_AdvertisesTheCoreSurface()
    {
        var tools = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var names = tools.Select(tool => tool.Name).ToArray();

        Assert.Contains("load_workspace", names);
        Assert.Contains("get_file_outline", names);
        Assert.Contains("find_usages", names);
        Assert.Contains("rename_symbol", names);
        Assert.True(names.Length >= 20, string.Join(", ", names));
    }

    [Fact]
    public async Task LoadWorkspace_ReportsProjectsAndNoFailures()
    {
        var text = await server.CallAsync("load_workspace", new() { ["path"] = Path.Combine(TerseServerFixture.FixtureRoot, "FixtureSolution.slnx") });

        Assert.Contains("projects=1", text, StringComparison.Ordinal);
        Assert.Contains("failures=0", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_FindsTheTypeByName()
    {
        var text = await server.CallAsync("search_symbols", new() { ["query"] = "OrderService" });

        Assert.Contains("T:Fixture.Trading.OrderService", text, StringComparison.Ordinal);
        Assert.Contains("EXACT", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_ListsEveryMemberWithoutBodies()
    {
        var text = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderService.cs" });

        Assert.Contains("OrderService  class", text, StringComparison.Ordinal);
        Assert.Contains("  OrderService.Submit  ", text, StringComparison.Ordinal);
        Assert.Contains("OrderService.PendingCount", text, StringComparison.Ordinal);
        Assert.DoesNotContain("M:Fixture.Trading.OrderService.Submit", text, StringComparison.Ordinal);
        Assert.DoesNotContain("repository.Submit(order)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_KeepsTheDocumentationIdForAMemberAShortNameCannotAddress()
    {
        var text = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/Awkward.cs" });

        Assert.DoesNotContain("M:Fixture.Trading.Awkward.#ctor", text, StringComparison.Ordinal);
        Assert.Contains("  Awkward.#ctor", text, StringComparison.Ordinal);
        Assert.Contains("M:Fixture.Trading.Awkward.Echo", text, StringComparison.Ordinal);
        Assert.Contains("M:Fixture.Trading.Awkward.op_Addition", text, StringComparison.Ordinal);
        Assert.Contains("  Awkward.Ordinary  ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_KeepsTheParameterListWhenTheOtherPartOfThePartialTypeOverloadsTheName()
    {
        var first = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/SplitHandler.cs" });
        var second = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/SplitHandler.Part.cs" });

        Assert.Contains("  SplitHandler.Route(int)  ", first, StringComparison.Ordinal);
        Assert.Contains("  SplitHandler.Dispatch  ", first, StringComparison.Ordinal);
        Assert.Contains("  SplitHandler.Route(string)  ", second, StringComparison.Ordinal);

        var resolved = await server.CallAsync("get_symbol", new() { ["symbolId"] = "SplitHandler.Route(string)" });

        Assert.Contains("M:Fixture.Trading.SplitHandler.Route(System.String)", resolved, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_ForATypeInTwoFiles_ListsTheMembersOfBothUnderTheirFiles()
    {
        foreach (var tool in (string[])["get_type_outline", "get_symbol_source"])
        {
            var text = (await server.CallAsync(tool, new() { ["symbolId"] = "T:Fixture.Trading.SplitHandler" })).Replace('\\', '/');

            Assert.Contains("SplitHandler  class public  parts=2\npart src/Fixture.Trading/SplitHandler.Part.cs:3-", text, StringComparison.Ordinal);
            Assert.Contains("\npart src/Fixture.Trading/SplitHandler.cs:3-", text, StringComparison.Ordinal);
            Assert.Contains("  SplitHandler.Route(string)  ", text, StringComparison.Ordinal);
            Assert.Contains("  SplitHandler.Route(int)  ", text, StringComparison.Ordinal);
            Assert.Contains("  SplitHandler.Dispatch  ", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task GetSymbolSource_OnAMemberWhosePayloadLooksLikeAConfidenceTag_ReturnsItByteForByte()
    {
        var text = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "SplitHandler.SampleTag" });

        Assert.Contains("SampleTag = \"  EXACT  \"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_ListsEnumsAndDelegates()
    {
        var text = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderSide.cs" });

        Assert.Contains("OrderSide  enum", text, StringComparison.Ordinal);
        Assert.Contains("OrderSide.Buy", text, StringComparison.Ordinal);
        Assert.Contains("OrderSubmitted  delegate", text, StringComparison.Ordinal);
        Assert.DoesNotContain("0 types", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_ReturnsOnlyThatMember()
    {
        var text = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)" });

        Assert.Contains("public bool Submit(Order order) => repository.Submit(order);", text, StringComparison.Ordinal);
        Assert.DoesNotContain("SubmitTwice", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindUsages_ReturnsSemanticReferencesOnly()
    {
        var text = await server.CallAsync("find_usages", new() { ["symbolId"] = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)" });

        Assert.Contains("OrderRouter.cs", text, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs", text, StringComparison.Ordinal);
        Assert.StartsWith("4 usages in ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindUsages_NamesTheMemberEachUsageSitsIn()
    {
        var text = await server.CallAsync("find_usages", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)",
            ["containers"] = true,
        });

        Assert.Contains("in OrderRouter.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("in -", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindUsages_WithoutContainers_StaysOneLinePerFile()
    {
        var text = await server.CallAsync("find_usages", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)",
        });

        Assert.DoesNotContain("  in ", text, StringComparison.Ordinal);
        Assert.Equal(2, text.Split('\n').Skip(1).Count(line => line.Contains(".cs  ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task FindUsages_MarksEachCallSiteAsProductionOrTestCode()
    {
        var text = await server.CallAsync("find_usages", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)",
        });

        Assert.Contains("  src ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("  test ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EveryReferenceAnOutlinePrints_ResolvesBackToASymbol()
    {
        foreach (var file in new[] { "OrderService.cs", "Awkward.cs", "OrderBook.cs", "Reconciler.cs" })
        {
            var outline = await server.CallAsync("get_file_outline", new()
            {
                ["path"] = "src/Fixture.Trading/" + file,
            });

            foreach (var reference in References(outline))
            {
                var symbol = await server.CallAsync("get_symbol", new() { ["symbolId"] = reference });

                Assert.DoesNotContain("ERROR", symbol, StringComparison.Ordinal);
            }
        }
    }

    private static IEnumerable<string> References(string outline) => outline
            .Split('\n')
            .Skip(1)
            .Where(line => line.Trim().Length > 0)
            .Where(line => !line.StartsWith("symbolIds=[", StringComparison.Ordinal))
            .Select(line => line.Trim().Split("  ", StringSplitOptions.RemoveEmptyEntries)[0]);

    [Fact]
    public async Task TheReferencesAnOutlinePrints_ResolveWhenFedStraightBackToAnotherTool()
    {
        var outline = await server.CallAsync("get_file_outline", new()
        {
            ["path"] = "src/Fixture.Trading/OrderService.cs",
        });

        var reference = outline
            .Split('\n')
            .First(line => line.Contains("OrderService.Submit  ", StringComparison.Ordinal))
            .Trim()
            .Split("  ", StringSplitOptions.RemoveEmptyEntries)[0];

        var symbol = await server.CallAsync("get_symbol", new() { ["symbolId"] = reference });

        Assert.DoesNotContain("ERROR", symbol, StringComparison.Ordinal);
        Assert.Contains("M:Fixture.Trading.OrderService.Submit", symbol, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_WithFullIds_StillEmitsDocumentationIds()
    {
        var text = await server.CallAsync("get_file_outline", new()
        {
            ["path"] = "src/Fixture.Trading/OrderService.cs",
            ["ids"] = "full",
        });

        Assert.Contains("M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASymbolCanBeAddressedByNameInsteadOfItsDocumentationId()
    {
        var text = await server.CallAsync("get_symbol", new() { ["symbolId"] = "OrderService.Submit" });

        Assert.Contains("Fixture.Trading", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANameThatMatchesSeveralSymbols_ListsThemInsteadOfGuessing()
    {
        var text = await server.CallAsync("get_symbol", new() { ["symbolId"] = "Submit" });

        Assert.Contains("ERROR AmbiguousSymbol", text, StringComparison.Ordinal);
        Assert.Contains("M:Fixture.Trading.", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANameWithAParameterCount_PicksTheRightOverload()
    {
        var text = await server.CallAsync("get_symbol", new() { ["symbolId"] = "Reconciler.Reconcile(Order)" });

        Assert.Contains("M:Fixture.Trading.Reconciler.Reconcile(Fixture.Trading.Order)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANameWithATwoParameterCount_PicksTheOtherOverload()
    {
        var text = await server.CallAsync("get_symbol", new()
        {
            ["symbolId"] = "Reconciler.Reconcile(Order, decimal)",
        });

        Assert.Contains("System.Decimal", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AGenericArgumentComma_DoesNotInflateTheParameterCount()
    {
        var text = await server.CallAsync("get_symbol", new()
        {
            ["symbolId"] = "Reconciler.Reconcile(Dictionary<string,int>, Order)",
        });

        Assert.Contains("System.Collections.Generic.Dictionary", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOverloadedNameWithNoParameterCount_ListsTheCandidatesAndDeclaresTheTotal()
    {
        var text = await server.CallAsync("get_symbol", new() { ["symbolId"] = "Reconciler.Reconcile" });

        Assert.Contains("resolves to 3 symbols", text, StringComparison.Ordinal);
        Assert.Contains("showing 3 of 3", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFullyQualifiedNameResolvesTheSameAsAShortOne()
    {
        var text = await server.CallAsync("get_symbol", new()
        {
            ["symbolId"] = "Fixture.Trading.OrderService.Submit",
        });

        Assert.Contains("M:Fixture.Trading.OrderService.Submit", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANameThatMatchesNothing_NamesTheNearestSymbols()
    {
        var text = await server.CallAsync("get_symbol", new() { ["symbolId"] = "OrderService.Submitt" });

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindImplementations_ResolvesThroughTheInterface()
    {
        var text = await server.CallAsync("find_implementations", new() { ["symbolId"] = "M:Fixture.Trading.IOrderRepository.Submit(Fixture.Trading.Order)" });

        Assert.Contains("InMemoryOrderRepository", text, StringComparison.Ordinal);
        Assert.Contains("NullOrderRepository", text, StringComparison.Ordinal);
        Assert.StartsWith("2 implementations", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindImplementations_WithMaxResultsOne_TruncatesButStillCountsThemAll()
    {
        var text = await server.CallAsync("find_implementations", new()
        {
            ["symbolId"] = "M:Fixture.Trading.IOrderRepository.Submit(Fixture.Trading.Order)",
            ["maxResults"] = 1,
        });

        Assert.StartsWith("1/2 implementations truncated", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbol_DescribesKindAndLocation()
    {
        var text = await server.CallAsync("get_symbol", new() { ["symbolId"] = "T:Fixture.Trading.OrderService" });

        Assert.Contains("class public", text, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetDiagnostics_OnACleanFixture_ReportsNone()
    {
        var text = await server.CallAsync("get_diagnostics", new() { ["minSeverity"] = "error" });

        Assert.Contains("0 diagnostics", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SymbolNotFound_ReturnsTheErrorCodeAndARemedy()
    {
        var text = await server.CallAsync("get_symbol", new() { ["symbolId"] = "M:Fixture.Trading.OrderService.NoSuchMethod" });

        Assert.Contains("ERROR SymbolNotFound", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListProjects_NamesTheFixtureProject()
    {
        var text = await server.CallAsync("list_projects", []);

        Assert.Contains("Fixture.Trading", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WorkspaceStatus_ReportsCountsBranchAndNoFailures()
    {
        var text = await server.CallAsync("workspace_status", []);

        Assert.Contains("projects=1", text, StringComparison.Ordinal);
        Assert.Contains("branch=", text, StringComparison.Ordinal);
        Assert.Contains("documents=", text, StringComparison.Ordinal);
        Assert.DoesNotContain("loadMs=", text, StringComparison.Ordinal);
        Assert.DoesNotContain("FAILED", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListWorkspaces_ReportsBranchAndWorktree()
    {
        var text = await server.CallAsync("list_workspaces", []);

        Assert.Contains("worktree=", text, StringComparison.Ordinal);
        Assert.Contains("branch=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbol_WithAnHtmlEscapedGenericParameterList_ResolvesTheSameOverload()
    {
        var escaped = await server.CallAsync("get_symbol", new()
        {
            ["symbolId"] = "Reconciler.Reconcile(Dictionary&lt;string,int&gt;, Order)",
        });

        Assert.DoesNotContain("ERROR", escaped, StringComparison.Ordinal);
        Assert.Contains("Reconcile", escaped, StringComparison.Ordinal);
        Assert.Contains("Dictionary", escaped, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_ByDefault_KeepsTheDocComment()
    {
        var text = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "Reconciler.Reconcile(Order)" });

        Assert.Contains("Reports whether the order carries any volume", text, StringComparison.Ordinal);
        Assert.Contains("order.Volume > 0", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WithCommentsOff_DropsTheDocCommentAndKeepsTheCode()
    {
        var text = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolId"] = "Reconciler.Reconcile(Order)",
            ["comments"] = false,
        });

        Assert.DoesNotContain("Reports whether the order carries any volume", text, StringComparison.Ordinal);
        Assert.DoesNotContain("///", text, StringComparison.Ordinal);
        Assert.Contains("order.Volume > 0", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WithCommentsOff_DropsAnInlineCommentWithoutLeavingItsLine()
    {
        var text = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolIds"] = new[] { "Reconciler.Reconcile(Order, decimal)" },
            ["comments"] = false,
        });

        Assert.DoesNotContain("deliberate inline comment", text, StringComparison.Ordinal);
        Assert.DoesNotContain("//", text, StringComparison.Ordinal);
        Assert.Contains("order.Volume > tolerance", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_WithParameterNamesOff_KeepsEveryTypeAndDropsOnlyTheNames()
    {
        var named = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/Reconciler.cs" });
        var typed = await server.CallAsync("get_file_outline", new()
        {
            ["path"] = "src/Fixture.Trading/Reconciler.cs",
            ["parameterNames"] = false,
        });

        Assert.Contains("Reconcile(Order order)", named, StringComparison.Ordinal);
        Assert.Contains("Reconcile(Order)", typed, StringComparison.Ordinal);
        Assert.DoesNotContain("Order order", typed, StringComparison.Ordinal);
        Assert.Contains("Dictionary<string, int>", typed, StringComparison.Ordinal);
        Assert.True(typed.Length < named.Length, typed);
    }

    [Fact]
    public async Task GetTypeOutline_WithParameterNamesOff_DropsThemThereToo()
    {
        var typed = await server.CallAsync("get_type_outline", new()
        {
            ["symbolId"] = "T:Fixture.Trading.Reconciler",
            ["parameterNames"] = false,
        });

        Assert.Contains("Reconcile(Order)", typed, StringComparison.Ordinal);
        Assert.DoesNotContain("Order order", typed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WithCommentsOff_NeverJoinsTheTokensACommentWasSeparating()
    {
        var text = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolId"] = "Reconciler.Butted",
            ["comments"] = false,
        });

        Assert.DoesNotContain("separator", text, StringComparison.Ordinal);
        Assert.DoesNotContain("and a trailing one", text, StringComparison.Ordinal);
        Assert.DoesNotContain("publicdecimal", text, StringComparison.Ordinal);
        Assert.DoesNotContain("returnorder", text, StringComparison.Ordinal);
        Assert.DoesNotContain("1 --1", text, StringComparison.Ordinal);
        Assert.Contains("public decimal Butted(Order order)", text, StringComparison.Ordinal);
        Assert.Contains("var negated = 1 - -1;", text, StringComparison.Ordinal);
        Assert.Contains("return order.Volume * negated;", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WithPath_ResolvesANameTheSolutionCannotDisambiguate()
    {
        var ambiguous = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "Route" });
        var scoped = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolId"] = "Route",
            ["path"] = "src/Fixture.Trading/OrderRouter.cs",
        });

        Assert.Contains("ERROR", ambiguous, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", scoped, StringComparison.Ordinal);
        Assert.Contains("service.Submit(order)", scoped, StringComparison.Ordinal);
        Assert.Contains("OrderRouter.cs", scoped, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WithAPathThatHoldsNoMatch_FallsBackToTheSolution()
    {
        var text = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolId"] = "OrderService.Submit",
            ["path"] = "src/Fixture.Trading/OrderBook.cs",
        });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("repository.Submit(order)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_WithAPathThatIsNotADocument_SaysSoInsteadOfIgnoringIt()
    {
        var missing = await server.CallAsync("get_type_outline", new()
        {
            ["symbolId"] = "OrderRouter",
            ["path"] = "src/Fixture.Trading/NoSuchFile.cs",
        });
        var scoped = await server.CallAsync("get_type_outline", new()
        {
            ["symbolId"] = "OrderRouter",
            ["path"] = "src/Fixture.Trading/OrderRouter.cs",
        });

        Assert.Contains("ERROR", missing, StringComparison.Ordinal);
        Assert.Contains("remedy:", missing, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", scoped, StringComparison.Ordinal);
        Assert.Contains("OrderRouter.Route", scoped, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WithSeveralIdsAndAPath_ResolvesEveryOneInsideThatFile()
    {
        var text = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolIds"] = new[] { "Route", "Retry" },
            ["path"] = "src/Fixture.Trading/OrderRouter.cs",
        });

        Assert.DoesNotContain("NOT_RESOLVED", text, StringComparison.Ordinal);
        Assert.Contains("2 symbols", text, StringComparison.Ordinal);
        Assert.Contains("service.Submit(order)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_ForAQualifiedNameWhoseMemberSaturates_ResolvesThroughTheContainingType()
    {
        var saturated = await server.CallAsync("search_symbols", new() { ["query"] = "Probe", ["maxResults"] = 200 });
        var text = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "ProbeHost.Probe" });

        Assert.True(saturated.Split('\n').Count(line => line.Contains("Probe", StringComparison.Ordinal)) > 100, saturated);
        Assert.DoesNotContain("SaturatedName", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("public static int Probe()", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_ForAnUnqualifiedNameThatSaturates_StillRefusesRatherThanGuessing()
    {
        var text = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "Saturate" });

        Assert.Contains("matches more than 100 symbols", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_ForANameWhoseOneExactMatchIsBuriedInFuzzyCandidates_ResolvesItInsteadOfRefusing()
    {
        var fuzzy = await server.CallAsync("search_symbols", new() { ["query"] = "Probe", ["maxResults"] = 200 });
        var text = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "Probe" });

        Assert.True(fuzzy.Split('\n').Count(line => line.Contains("Probe", StringComparison.Ordinal)) > 100, fuzzy);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("public static int Probe()", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_ForAQualifiedNameThatStillSaturates_TellsYouToPassTheDocumentationId()
    {
        var text = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "Fixture.Trading.Saturate" });

        Assert.Contains("matches more than 100 symbols", text, StringComparison.Ordinal);
        Assert.Contains("is already qualified", text, StringComparison.Ordinal);
        Assert.Contains("symbolId=\"T:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("qualify the name with its containing type", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_OfAWideFile_NamesTheContainsParameterItNeverTruncatedInto()
    {
        var text = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/ProbeSaturation.cs" });

        Assert.DoesNotContain("truncated", text, StringComparison.Ordinal);
        Assert.Contains(" members, names only - contains= or all=true for signatures", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_OfANarrowFile_NamesNoParameterItDoesNotNeed()
    {
        var text = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderService.cs" });

        Assert.DoesNotContain("narrow with contains=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_FilteredOnAWideFile_DoesNotSteerToTheParameterItAlreadyUsed()
    {
        var text = await server.CallAsync("get_file_outline", new()
        {
            ["path"] = "src/Fixture.Trading/ProbeSaturation.cs",
            ["contains"] = "Probe01",
        });

        Assert.DoesNotContain("narrow with contains=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_QualifiedByATypeThatDeclaresNoSuchMember_BlamesTheQualifierNotTheName()
    {
        var text = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "ProbeNames.Probe" });

        Assert.Contains("ERROR SymbolNotFound", text, StringComparison.Ordinal);
        Assert.Contains("declares no such member", text, StringComparison.Ordinal);
        Assert.Contains("ProbeNames.Probe001", text, StringComparison.Ordinal);
        Assert.DoesNotContain("matches more than 100 symbols", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Awkward.Weigh(Boxed<IHandler>)", "public int Weigh(Boxed<IHandler> boxed)")]
    [InlineData("Awkward.Weigh((IHandler Left, IHandler Right))", "public int Weigh((IHandler Left, IHandler Right) pair)")]
    [InlineData("Awkward.Weigh((IHandler, IHandler))", "public int Weigh((IHandler Left, IHandler Right) pair)")]
    [InlineData("Awkward.Weigh(Fixture.Trading.Boxed<Fixture.Trading.IHandler>)", "public int Weigh(Boxed<IHandler> boxed)")]
    [InlineData("Awkward.Weigh(Boxed<IHandler> boxed)", "public int Weigh(Boxed<IHandler> boxed)")]
    [InlineData("Awkward.Weigh((IHandler Left, IHandler Right) pair)", "public int Weigh((IHandler Left, IHandler Right) pair)")]
    [InlineData("Awkward.Weigh(int count)", "public int Weigh(int count)")]
    [InlineData("Awkward.Weigh(int)", "public int Weigh(int count)")]
    public async Task GetSymbolSource_ForAnOverloadWhoseParameterCarriesTypeArguments_ResolvesTheShortForm(
        string reference,
        string expected)
    {
        var source = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = reference });

        Assert.DoesNotContain("ERROR", source, StringComparison.Ordinal);
        Assert.Contains(expected, source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Awkward.Weigh(IHandler)")]
    [InlineData("Awkward.Weigh(int [])")]
    [InlineData("Awkward.Weigh(int[])")]
    [InlineData("Awkward.Weigh(int,)")]
    [InlineData("Awkward.Weigh(Boxed<IHandler,>)")]
    [InlineData("Awkward.Weigh((IHandler, IHandler,))")]
    public async Task GetSymbolSource_ForAParameterListNoOverloadDeclares_RefusesInsteadOfPickingOne(string reference)
    {
        var source = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = reference });

        Assert.StartsWith("ERROR SymbolNotFound", source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_ForTwoEmptySlotsMatchingTwoOverloads_AnswersBothUnderTheirOwnIds()
    {
        var source = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "Reconciler.Reconcile(,)" });

        Assert.DoesNotContain("ERROR", source, StringComparison.Ordinal);
        Assert.Contains("2 overloads", source, StringComparison.Ordinal);
        Assert.Contains("overload Reconciler.Reconcile(Order, decimal)", source, StringComparison.Ordinal);
        Assert.Contains("overload Reconciler.Reconcile(Dictionary<string, int>, Order)", source, StringComparison.Ordinal);
        Assert.Contains("order.Volume > tolerance", source, StringComparison.Ordinal);
        Assert.Contains("pending.Count + Reconcile(order)", source, StringComparison.Ordinal);
        Assert.DoesNotContain("order.Volume > 0 ? 1 : 0", source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Reconciler.Reconcile(Order, )", "public int Reconcile(Order order, decimal tolerance)")]
    [InlineData("Reconciler.Reconcile(Order,)", "public int Reconcile(Order order, decimal tolerance)")]
    [InlineData("Reconciler.Reconcile(, Order)", "public int Reconcile(Dictionary<string, int> pending, Order order)")]
    public async Task GetSymbolSource_ForAnEmptyParameterSlot_KeepsTheArityItWasAskedFor(string reference, string expected)
    {
        var source = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = reference });

        Assert.DoesNotContain("ERROR", source, StringComparison.Ordinal);
        Assert.Contains(expected, source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_WithAFilterTheMetadataFallbackCannotHonour_DeclinesInsteadOfAnsweringOffFilter()
    {
        var unfiltered = await server.CallAsync("search_symbols", new() { ["query"] = "JsonSerializer" });
        var byKind = await server.CallAsync("search_symbols", new() { ["query"] = "JsonSerializer", ["kind"] = "method" });
        var byScope = await server.CallAsync("search_symbols", new() { ["query"] = "JsonSerializer", ["scope"] = "src" });

        Assert.Contains("from referenced assemblies", unfiltered, StringComparison.Ordinal);
        Assert.Contains("JsonSerializer", unfiltered, StringComparison.Ordinal);

        Assert.StartsWith("0 symbols", byKind, StringComparison.Ordinal);
        Assert.Contains("holds types only", byKind, StringComparison.Ordinal);
        Assert.Contains("kind=method", byKind, StringComparison.Ordinal);
        Assert.DoesNotContain("EXACT", byKind, StringComparison.Ordinal);

        Assert.StartsWith("0 symbols", byScope, StringComparison.Ordinal);
        Assert.Contains("neither src nor test", byScope, StringComparison.Ordinal);
        Assert.DoesNotContain("EXACT", byScope, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_WithATypeKind_StillReachesTheReferencedAssemblies()
    {
        var text = await server.CallAsync("search_symbols", new() { ["query"] = "JsonSerializer", ["kind"] = "class" });

        Assert.Contains("from referenced assemblies", text, StringComparison.Ordinal);
        Assert.Contains("JsonSerializer", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_WithKindTypeOrRecord_MatchesRecordStructsAndRecordClasses()
    {
        var asType = await server.CallAsync("search_symbols", new() { ["query"] = "Money", ["kind"] = "type" });
        var asRecord = await server.CallAsync("search_symbols", new() { ["query"] = "Money", ["kind"] = "record" });
        var recordClass = await server.CallAsync("search_symbols", new() { ["query"] = "Order", ["kind"] = "record" });
        var asClass = await server.CallAsync("search_symbols", new() { ["query"] = "Order", ["kind"] = "class" });

        Assert.Contains("T:Fixture.Trading.Money  struct", asType, StringComparison.Ordinal);
        Assert.DoesNotContain("holds types only", asType, StringComparison.Ordinal);
        Assert.Contains("T:Fixture.Trading.Money  struct", asRecord, StringComparison.Ordinal);
        Assert.Contains("T:Fixture.Trading.Order  class", recordClass, StringComparison.Ordinal);
        Assert.DoesNotContain("T:Fixture.Trading.OrderService", recordClass, StringComparison.Ordinal);
        Assert.Contains("T:Fixture.Trading.Order  class", asClass, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_WithAnUnknownKind_IsRefusedNamingTheAcceptedKinds()
    {
        var text = await server.CallAsync("search_symbols", new() { ["query"] = "Money", ["kind"] = "bogus" });

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("kind='bogus'", text, StringComparison.Ordinal);
        Assert.Contains("remedy: pass one of type, class, record, struct", text, StringComparison.Ordinal);
        Assert.DoesNotContain("holds types only", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_OnAWideType_AnswersItsMemberCountInsteadOfItsMembers()
    {
        var capped = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/WideSurface.cs" });
        var whole = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/WideSurface.cs", ["all"] = true });
        var filtered = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/WideSurface.cs", ["contains"] = "Slot4" });

        Assert.Contains("45 members, names only - contains= or all=true for signatures", capped, StringComparison.Ordinal);
        Assert.DoesNotContain("WideSurface.Slot1", capped, StringComparison.Ordinal);
        Assert.DoesNotContain("WideSurface.Slot40", capped, StringComparison.Ordinal);

        Assert.Contains("WideSurface.Slot45", whole, StringComparison.Ordinal);
        Assert.Contains("WideSurface.Slot40", filtered, StringComparison.Ordinal);
        Assert.True(whole.Length > capped.Length * 3);
    }

    [Fact]
    public async Task GetFileOutline_OnACappedType_DoesNotAlsoPrintTheWideOutlineSteer()
    {
        var capped = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/WideSurface.cs" });
        var whole = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/WideSurface.cs", ["all"] = true });

        Assert.Contains("45 members, names only - contains= or all=true for signatures", capped, StringComparison.Ordinal);
        Assert.DoesNotContain("45 members - narrow with contains=", capped, StringComparison.Ordinal);
        Assert.Contains("45 members - narrow with contains=", whole, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbol_WithSymbolIds_DescribesEachAndCountsOnlyTheOnesThatResolved()
    {
        var text = await server.CallAsync("get_symbol", new()
        {
            ["symbolIds"] = new[] { "OrderService.Submit", "NoSuchSymbolAnywhere" },
        });

        Assert.StartsWith("1/2 symbols", text, StringComparison.Ordinal);
        Assert.Contains("NOT_RESOLVED NoSuchSymbolAnywhere", text, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WhenOneIdDoesNotResolve_CountsWhatItAnsweredNotWhatItWasAsked()
    {
        var text = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolIds"] = new[] { "OrderService.Submit", "NoSuchSymbolAnywhere" },
        });

        Assert.StartsWith("1/2 symbols", text, StringComparison.Ordinal);
        Assert.Contains("NOT_RESOLVED NoSuchSymbolAnywhere", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_WhenOneIdDoesNotResolve_CountsWhatItAnsweredNotWhatItWasAsked()
    {
        var text = await server.CallAsync("get_type_outline", new()
        {
            ["symbolIds"] = new[] { "OrderService", "NoSuchTypeAnywhere" },
        });

        Assert.StartsWith("1/2 types", text, StringComparison.Ordinal);
        Assert.Contains("NOT_RESOLVED NoSuchTypeAnywhere", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindRegistrations_TakesSymbolAndNameAsAliasesForQuery()
    {
        var byQuery = await server.CallAsync("find_registrations", new() { ["query"] = "IOrderRepository" });
        var bySymbol = await server.CallAsync("find_registrations", new() { ["symbol"] = "IOrderRepository" });
        var byName = await server.CallAsync("find_registrations", new() { ["name"] = "IOrderRepository" });

        Assert.DoesNotContain("ERROR", byQuery, StringComparison.Ordinal);
        Assert.Equal(byQuery, bySymbol, StringComparer.Ordinal);
        Assert.Equal(byQuery, byName, StringComparer.Ordinal);
    }

    [Fact]
    public async Task FindRegistrations_WithNoQueryAtAll_NamesEveryNameItAccepts()
    {
        var text = await server.CallAsync("find_registrations", []);

        Assert.StartsWith("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
        Assert.Contains("query", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_BatchedAndVerbose_RestoresTheFullSummaryItAlwaysAnswered()
    {
        var complete = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolIds"] = new[] { "OrderService.Submit", "OrderService" },
            ["verbose"] = true,
        });
        var partial = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolIds"] = new[] { "OrderService.Submit", "NoSuchSymbolAnywhere" },
            ["verbose"] = true,
        });

        Assert.Contains("2 symbols (truncated=false, total=2)", complete, StringComparison.Ordinal);
        Assert.Contains("1/2 symbols (resolved=1, total=2)", partial, StringComparison.Ordinal);
        Assert.DoesNotContain("truncated=true", partial, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_OnAWideType_StillListsItsMembersBecauseTheCallerAlreadyNamedIt()
    {
        var typeOutline = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "T:Fixture.Trading.WideSurface" });
        var fileOutline = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/WideSurface.cs" });

        Assert.Contains("WideSurface.Slot40", typeOutline, StringComparison.Ordinal);
        Assert.Contains("40 of 45 members - contains= or all=true", typeOutline, StringComparison.Ordinal);
        Assert.Contains("45 members, names only - contains= or all=true for signatures", fileOutline, StringComparison.Ordinal);
        Assert.DoesNotContain("WideSurface.Slot40", fileOutline, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_ForATypeWiderThanTheMemberCap_AnswersGroupedNamesInsteadOfOnlyACount()
    {
        var grouped = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/WideSurface.cs" });
        var full = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/WideSurface.cs", ["all"] = true });

        Assert.Contains("45 members, names only", grouped, StringComparison.Ordinal);
        Assert.Contains("public: Slot01, Slot02,", grouped, StringComparison.Ordinal);
        Assert.Contains("Slot45", grouped, StringComparison.Ordinal);
        Assert.DoesNotContain("public int Slot01()", grouped, StringComparison.Ordinal);
        Assert.Contains("public int Slot01()", full, StringComparison.Ordinal);
        Assert.True(
            grouped.Length * 3 < full.Length,
            string.Create(CultureInfo.InvariantCulture, $"the grouped outline costs {grouped.Length} characters against {full.Length} for the full one"));
    }

    [Fact]
    public async Task FindImplementations_ForABaseClass_NamesEveryDerivedTypeTransitively()
    {
        var text = await server.CallAsync("find_implementations", new() { ["symbolId"] = "T:Fixture.Trading.Gateway" });

        Assert.Contains("FixGateway", text, StringComparison.Ordinal);
        Assert.Contains("RestGateway", text, StringComparison.Ordinal);
        Assert.StartsWith("2 implementations", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindImplementations_ForAnAbstractMember_NamesTheOverride()
    {
        var text = await server.CallAsync("find_implementations", new() { ["symbol"] = "Gateway.TryQuote" });

        Assert.Contains("FixGateway.TryQuote", text, StringComparison.Ordinal);
        Assert.StartsWith("1 implementations", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindImplementations_ForASealedTypeNothingDerivesFrom_SaysWhyTheListIsEmpty()
    {
        var text = await server.CallAsync("find_implementations", new() { ["symbolId"] = "T:Fixture.Trading.RestGateway" });

        Assert.StartsWith("0 implementations", text, StringComparison.Ordinal);
        Assert.Contains("RestGateway is a sealed class, so nothing can derive from it", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_ForAParameterCarryingAnAttribute_KeepsTheAttribute()
    {
        var text = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "T:Fixture.Trading.Gateway" });

        Assert.Contains("[NotNullWhen(true)] out string? quote", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_ForAParameterWithoutAttributes_LeavesTheSignatureUnchanged()
    {
        var text = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/IOrderRepository.cs" });

        Assert.Contains("bool Submit(Order order)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Submit([", text, StringComparison.Ordinal);
        Assert.DoesNotContain("(Order order)  [", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_ForAParameterAttributeWithALongArgument_ElidesTheArgumentInsteadOfInliningIt()
    {
        var text = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "T:Fixture.Trading.RestGateway" });

        Assert.Contains("[Description(...)] string mode", text, StringComparison.Ordinal);
        Assert.DoesNotContain("never an empty string", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_ForAParameterAttributeCarryingAQuote_EscapesItAndKeepsOneRecordPerLine()
    {
        var text = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "T:Fixture.Trading.RestGateway" });
        var record = text.Split('\n').Single(line => line.Contains("[Description(", StringComparison.Ordinal));

        Assert.Contains("TryRoute", record, StringComparison.Ordinal);
        Assert.Contains("[Description(\"a\\\"b\")] int tag", record, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_WithContainsNamingTheConstructor_ListsTheConstructor()
    {
        var byMarker = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderService.cs", ["contains"] = "#ctor" });
        var byCall = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderService.cs", ["contains"] = "OrderService(" });

        Assert.Contains("public OrderService(IOrderRepository repository)", byMarker, StringComparison.Ordinal);
        Assert.Contains("1 of 7 members", byMarker, StringComparison.Ordinal);
        Assert.Contains("public OrderService(IOrderRepository repository)", byCall, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WithPathAndAConstructorName_ReturnsTheConstructor()
    {
        var scoped = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "OrderService.#ctor", ["path"] = "src/Fixture.Trading/OrderService.cs" });
        var unscoped = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "OrderService.#ctor" });

        Assert.Contains("public OrderService(IOrderRepository repository) => this.repository = repository;", scoped, StringComparison.Ordinal);
        Assert.Contains("public OrderService(IOrderRepository repository) => this.repository = repository;", unscoped, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WithAMetadataConstructorName_ReturnsTheConstructorTheHashFormReturns()
    {
        var metadata = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "OrderService..ctor" });
        var hash = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "OrderService.#ctor" });

        Assert.DoesNotContain("ERROR", metadata, StringComparison.Ordinal);
        Assert.Contains("public OrderService(IOrderRepository repository) => this.repository = repository;", metadata, StringComparison.Ordinal);
        Assert.Contains("public OrderService(IOrderRepository repository) => this.repository = repository;", hash, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_OnAPrimaryConstructor_ReturnsTheTypeHeaderThroughItsParameterList()
    {
        var metadata = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "Scattered..ctor" });
        var hash = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "Scattered.#ctor" });
        var bare = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "Scattered.#ctor", ["comments"] = false });

        foreach (var text in (string[])[metadata, hash, bare])
        {
            Assert.Contains("Awkward.cs:40-40", text, StringComparison.Ordinal);
            Assert.Contains("public sealed class Scattered(int offset)", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Pick", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Between", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task GetSymbolSource_OnAMemberTheTypeDoesNotDeclare_OffersItsConstructorAmongTheNearest()
    {
        var text = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "OrderRouter.Constructor" });

        Assert.Contains("declares no such member", text, StringComparison.Ordinal);
        Assert.Contains("OrderRouter.#ctor(OrderService)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_WithADirectoryAsItsPath_SearchesEveryFileUnderIt()
    {
        var text = await server.CallAsync("search_text", new() { ["query"] = "class OrderRouter", ["path"] = "src/Fixture.Trading" });

        Assert.StartsWith("1 matches", text, StringComparison.Ordinal);
        Assert.Contains("OrderRouter.cs", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchText_OverALogPastSixteenMegabytes_FindsEveryLineWithItsNumber()
    {
        var root = Directory.CreateTempSubdirectory("terse-long-log-").FullName;
        var filler = new string('x', 99);
        var lines = Enumerable.Range(1, 250_000).Select(line => line is 1 or 90_000 or 250_000 ? "needle in line " + line : filler);

        try
        {
            await File.WriteAllLinesAsync(Path.Combine(root, "long.log"), lines, TestContext.Current.CancellationToken);

            var listed = await server.CallAsync("search_text", new() { ["query"] = "needle", ["root"] = root });
            var counted = await server.CallAsync("search_regex", new() { ["query"] = "^needle", ["root"] = root, ["countOnly"] = true });

            Assert.StartsWith("3 matches", listed, StringComparison.Ordinal);
            Assert.Contains("long.log:1  needle in line 1\n", listed, StringComparison.Ordinal);
            Assert.Contains("long.log:90000  needle in line 90000", listed, StringComparison.Ordinal);
            Assert.Contains("long.log:250000  needle in line 250000", listed, StringComparison.Ordinal);
            Assert.Contains("3 matching lines", counted, StringComparison.Ordinal);
        }
        finally
        {
            TerseTempSolution.Delete(root);
        }
    }

    [Fact]
    public async Task SearchText_OverAWideTextFileTooLargeToScan_NamesTheFileItSkipped()
    {
        var root = Directory.CreateTempSubdirectory("terse-oversized-").FullName;

        try
        {
            await File.WriteAllBytesAsync(Path.Combine(root, "huge.log"), [0xFF, 0xFE, .. new byte[17 * 1024 * 1024]], TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(root, "small.log"), "nothing here", TestContext.Current.CancellationToken);

            var text = await server.CallAsync("search_text", new() { ["query"] = "needle", ["root"] = root });

            Assert.Contains("skipped 1 files over 2048 MB, or UTF-16 over 16 MB", text, StringComparison.Ordinal);
            Assert.Contains("huge.log", text, StringComparison.Ordinal);
        }
        finally
        {
            TerseTempSolution.Delete(root);
        }
    }

    [Fact]
    public async Task GetFileOutline_WithContainsMerelySpellingCtorInsideAWord_DoesNotListTheConstructor()
    {
        var text = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderService.cs", ["contains"] = "Factor" });

        Assert.DoesNotContain("public OrderService(IOrderRepository repository)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindImplementations_ForANonVirtualMember_AnswersZeroWithTheReason()
    {
        var text = await server.CallAsync("find_implementations", new() { ["symbol"] = "RestGateway.TryRoute" });

        Assert.StartsWith("0 implementations", text, StringComparison.Ordinal);
        Assert.Contains("TryRoute is not virtual, abstract or an interface member, so nothing can override it", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_WithContainsNamingAConstant_ListsTheConstant()
    {
        var text = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/ProbeSaturation.cs", ["contains"] = "Probe001" });

        Assert.Contains("  ProbeNames.Probe001  ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ProbeNames.Probe002", text, StringComparison.Ordinal);
        Assert.Contains("  1 of ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_WithContainsNamingAField_ListsTheFieldAndCountsIt()
    {
        var text = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderService.cs", ["contains"] = "repo" });

        Assert.Contains("  OrderService.repository  ", text, StringComparison.Ordinal);
        Assert.Contains("  1 of 7 members", text, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderService.Submit", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_WithContainsNamingAField_ListsTheField()
    {
        var text = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "T:Fixture.Trading.OrderService", ["contains"] = "repo" });

        Assert.Contains("  OrderService.repository  ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderService.PendingCount", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_WithoutContains_KeepsItsFormatAndListsNoField()
    {
        var text = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderService.cs" });

        Assert.Contains("  OrderService.Submit  ", text, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderService.repository", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindUsages_ForADocumentationIdSpelledWithAKeywordParameter_ResolvesThroughTheNamePathAndSaysSo()
    {
        var keyword = await server.CallAsync("find_usages", new() { ["symbolId"] = "M:Fixture.Trading.SplitHandler.Route(string)" });
        var exact = await server.CallAsync("find_usages", new() { ["symbolId"] = "M:Fixture.Trading.SplitHandler.Route(System.String)" });

        Assert.DoesNotContain("ERROR", keyword, StringComparison.Ordinal);
        Assert.Contains("1 usages in 1 files", keyword, StringComparison.Ordinal);
        Assert.Contains("SplitHandler.cs", keyword, StringComparison.Ordinal);
        Assert.Contains("resolved from name: M:Fixture.Trading.SplitHandler.Route(System.String)~System.Int32", keyword, StringComparison.Ordinal);
        Assert.DoesNotContain("resolved from name", exact, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_ForADocumentationIdSpelledWithAKeywordParameter_PicksThatOverloadOnly()
    {
        var source = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "M:Fixture.Trading.SplitHandler.Route(int)" });

        Assert.Contains("value + 1", source, StringComparison.Ordinal);
        Assert.DoesNotContain("value.Length", source, StringComparison.Ordinal);
        Assert.Contains("resolved from name: M:Fixture.Trading.SplitHandler.Route(System.Int32)~System.Int32", source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_ForAMethodIdWithoutItsParameterList_ResolvesTheOnlyOverloadAndSaysWhichIdItTook()
    {
        var source = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "M:Fixture.Trading.OrderBook.Remove" });

        Assert.Contains("orders.Remove(order)", source, StringComparison.Ordinal);
        Assert.Contains("resolved from name: M:Fixture.Trading.OrderBook.Remove(Fixture.Trading.Order)~System.Boolean", source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbol_ForAnIdThatDoesNotResolve_SuggestsTheSameTypeAndItsImplementationsBeforeStrangers()
    {
        var sameType = await server.CallAsync("get_symbol", new() { ["symbolId"] = "P:Fixture.Trading.OrderService.Submit" });
        var family = await server.CallAsync("get_symbol", new() { ["symbolId"] = "P:Fixture.Trading.IOrderRepository.Submit" });
        var implementation = family.IndexOf("M:Fixture.Trading.NullOrderRepository.Submit", StringComparison.Ordinal);
        var stranger = family.IndexOf("M:Fixture.Trading.OrderService.Submit", StringComparison.Ordinal);

        Assert.Contains("): M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)~System.Boolean", sameType, StringComparison.Ordinal);
        Assert.Contains("): M:Fixture.Trading.IOrderRepository.Submit(Fixture.Trading.Order)~System.Boolean", family, StringComparison.Ordinal);
        Assert.InRange(implementation, 0, stranger < 0 ? int.MaxValue : stranger);
    }

    [Theory]
    [InlineData("M:Fixture.Trading.SplitHandler.Route(long)")]
    [InlineData("M:Fixture.Trading.SplitHandler.Route")]
    [InlineData("P:Fixture.Trading.SplitHandler.Dispatch")]
    [InlineData("F:Fixture.Trading.SplitHandler.Route(string)")]
    public async Task FindUsages_ForADocumentationIdTheNamePathCannotProve_KeepsRefusing(string id)
    {
        var text = await server.CallAsync("find_usages", new() { ["symbolId"] = id });

        Assert.StartsWith("ERROR SymbolNotFound", text, StringComparison.Ordinal);
        Assert.DoesNotContain("resolved from name", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WithSymbolIdsHoldingAKeywordSpelledId_TagsOnlyThatEntryResolvedFromName()
    {
        var text = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolIds"] = new[] { "M:Fixture.Trading.SplitHandler.Route(int)", "M:Fixture.Trading.SplitHandler.Route(System.String)" },
        });
        var note = text.IndexOf("resolved from name: M:Fixture.Trading.SplitHandler.Route(System.Int32)~System.Int32", StringComparison.Ordinal);

        Assert.InRange(note, text.IndexOf("value + 1", StringComparison.Ordinal), text.IndexOf("value.Length", StringComparison.Ordinal));
        Assert.Equal(-1, text.IndexOf("resolved from name", note + 1, StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetSymbol_WithSymbolIdsHoldingAMethodIdWithoutItsParameterList_SaysWhichIdItTook()
    {
        var text = await server.CallAsync("get_symbol", new()
        {
            ["symbolIds"] = new[] { "M:Fixture.Trading.OrderBook.Remove", "T:Fixture.Trading.OrderBook" },
        });

        Assert.Contains("2 symbols", text, StringComparison.Ordinal);
        Assert.Contains("resolved from name: M:Fixture.Trading.OrderBook.Remove(Fixture.Trading.Order)~System.Boolean", text, StringComparison.Ordinal);
        Assert.Equal(text.IndexOf("resolved from name", StringComparison.Ordinal), text.LastIndexOf("resolved from name", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetTypeOutline_WithSymbolIdsHoldingAShortNamespaceTypeId_TagsThatEntryResolvedFromName()
    {
        var text = await server.CallAsync("get_type_outline", new()
        {
            ["symbolIds"] = new[] { "T:Trading.OrderBook", "T:Fixture.Trading.OrderService" },
        });
        var note = text.IndexOf("resolved from name: T:Fixture.Trading.OrderBook", StringComparison.Ordinal);

        Assert.InRange(note, 0, text.IndexOf("\nOrderService  ", StringComparison.Ordinal));
        Assert.Equal(-1, text.IndexOf("resolved from name", note + 1, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("get_symbol", "symbolId", "symbol", false)]
    [InlineData("get_symbol_source", "symbolId", "symbol", false)]
    [InlineData("get_type_outline", "symbolId", "symbol", false)]
    [InlineData("find_usages", "symbolId", "symbol", false)]
    [InlineData("find_implementations", "symbolId", "symbol", false)]
    [InlineData("replace_symbol_body", "symbolId", "symbol", true)]
    [InlineData("replace_symbol", "symbolId", "symbol", true)]
    [InlineData("delete_symbol", "symbolId", "symbol", true)]
    [InlineData("rename_symbol", "symbolId", "symbol", true)]
    [InlineData("change_signature", "symbolId", "symbol", true)]
    [InlineData("add_member", "typeSymbolId", "symbol", true)]
    [InlineData("add_member", "typeSymbolId", "symbolId", true)]
    [InlineData("extract_interface", "typeSymbolId", "symbol", true)]
    [InlineData("move_type_to_file", "typeSymbolId", "symbol", true)]
    [InlineData("move_type_to_namespace", "typeSymbolId", "symbol", true)]
    [InlineData("analyze", "minSeverity", "severity", false)]
    [InlineData("get_diagnostics", "minSeverity", "severity", false)]
    [InlineData("unload_workspace", "path", "workspace", false)]
    public async Task AliasedParameter_PassedTwiceWithDifferentValues_IsRefusedNamingBothInsteadOfDroppingOne(string tool, string first, string second, bool mutating)
    {
        var text = await server.CallAsync(tool, mutating
            ? new() { [first] = "OrderService", [second] = "IOrderRepository", ["dryRun"] = true }
            : new() { [first] = "OrderService", [second] = "IOrderRepository" });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("'" + first + "' and '" + second + "' name the same parameter", text, StringComparison.Ordinal);
        Assert.Contains("remedy: pass only one of them - " + first + "=\"OrderService\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WithSymbolIdAndTheSameSymbol_AnswersThatMember()
    {
        var text = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolId"] = "OrderService.Submit",
            ["symbol"] = "OrderService.Submit",
        });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("public bool Submit(Order order)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_WithACapitalisedTypeKindAndNoSourceMatch_AnswersFromTheReferencedAssemblies()
    {
        var text = await server.CallAsync("search_symbols", new() { ["query"] = "StringBuilder", ["kind"] = "Class" });

        Assert.Contains("T:System.Text.StringBuilder", text, StringComparison.Ordinal);
        Assert.DoesNotContain("cannot answer kind=", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_WithKindInterfaceAndOnlyAReferencedClassMatching_ListsNoClass()
    {
        var text = await server.CallAsync("search_symbols", new() { ["query"] = "StringBuilder", ["kind"] = "interface" });

        Assert.Contains("0 symbols", text, StringComparison.Ordinal);
        Assert.DoesNotContain("T:System.Text.StringBuilder", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_WithKindInterfaceInAnyCase_StillListsAReferencedInterface()
    {
        var text = await server.CallAsync("search_symbols", new() { ["query"] = "IDisposable", ["kind"] = "Interface" });

        Assert.Contains("T:System.IDisposable", text, StringComparison.Ordinal);
        Assert.Contains("interface public IDisposable", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_ForAnOverloadedNameWithNoParameterList_AnswersEveryOverloadInOneCall()
    {
        var source = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "Reconciler.Reconcile" });

        Assert.DoesNotContain("AmbiguousSymbol", source, StringComparison.Ordinal);
        Assert.Contains("3 overloads", source, StringComparison.Ordinal);
        Assert.Equal(3, source.Split('\n').Count(line => line.StartsWith("overload Reconciler.Reconcile(", StringComparison.Ordinal)));
        Assert.Contains("order.Volume > 0 ? 1 : 0", source, StringComparison.Ordinal);
        Assert.Contains("order.Volume > tolerance", source, StringComparison.Ordinal);
        Assert.Contains("pending.Count + Reconcile(order)", source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_ForABareOverloadedNameWithItsPath_AnswersEveryOverloadThatFileDeclares()
    {
        var source = await server.CallAsync("get_symbol_source", new()
        {
            ["symbol"] = "Reconcile",
            ["path"] = "src/Fixture.Trading/Reconciler.cs",
        });

        Assert.DoesNotContain("ERROR", source, StringComparison.Ordinal);
        Assert.Contains("3 overloads", source, StringComparison.Ordinal);
        Assert.Contains("overload Reconciler.Reconcile(Order)", source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WithAnOverloadedNameInABatch_AnswersItsOverloadsInsteadOfNotResolved()
    {
        var source = await server.CallAsync("get_symbol_source", new()
        {
            ["symbolIds"] = new[] { "Reconciler.Reconcile", "Reconciler.Butted" },
        });

        Assert.DoesNotContain("NOT_RESOLVED", source, StringComparison.Ordinal);
        Assert.Contains("2 symbols", source, StringComparison.Ordinal);
        Assert.Contains("overload Reconciler.Reconcile(Order, decimal)", source, StringComparison.Ordinal);
        Assert.Contains("order.Volume * negated", source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_ForANameDeclaredByDifferentTypes_StillRefuses()
    {
        var source = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "Submit" });

        Assert.StartsWith("ERROR AmbiguousSymbol", source, StringComparison.Ordinal);
        Assert.DoesNotContain("overload ", source, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbolBody_ForAnOverloadedName_StillRefusesWhereTheReadAnswers()
    {
        var edit = await server.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = "Reconciler.Reconcile",
            ["body"] = "=> 0",
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR AmbiguousSymbol", edit, StringComparison.Ordinal);
        Assert.DoesNotContain("overload ", edit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchSymbols_WithQueries_TagsEveryRecordByTheQueryThatFoundIt()
    {
        var text = await server.CallAsync("search_symbols", new() { ["queries"] = new[] { "OrderService", "OrderRouter" }, ["kind"] = "class" });
        var lines = text.Split('\n');

        Assert.Contains(lines, line => line.StartsWith("q1 ", StringComparison.Ordinal) && line.Contains("OrderService.cs", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("q2 ", StringComparison.Ordinal) && line.Contains("OrderRouter.cs", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.StartsWith("q2 ", StringComparison.Ordinal) && line.Contains("OrderService.cs", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SearchSymbols_WithTwoQueriesMatchingOneType_AnswersOneRecordCarryingBothTags()
    {
        var text = await server.CallAsync("search_symbols", new() { ["queries"] = new[] { "OrderService", "Service" }, ["kind"] = "class" });

        Assert.Single(text.Split('\n'), line => line.StartsWith("q1,q2 ", StringComparison.Ordinal) && line.Contains("OrderService.cs", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetSymbolSource_ForAMemberTheTypeDoesNotDeclare_ListsTheNearestMembersFirstAndSaysHowManyItShows()
    {
        var text = await server.CallAsync("get_symbol_source", new() { ["symbolId"] = "Awkward.Weighs" });

        Assert.Matches(@"remedy: members of 'Awkward' \(5 of [6-9], nearest first\): Awkward\.Weigh\(", text);
    }

    [Fact]
    public async Task GetSymbolSource_ForEveryContainerASearchHitNames_ResolvesThatDeclaration()
    {
        var hits = await server.CallAsync("search_text", new()
        {
            ["queries"] = new[] { "seed - value", "operator +", "public Awkward(int seed)" },
            ["glob"] = "src/Fixture.Trading/Awkward.cs",
            ["containers"] = true,
        });
        var containers = hits.Split('\n').Where(line => line.Contains("Awkward.cs:", StringComparison.Ordinal)).Select(line => line.Split("  ")[1]).Select(tagged => tagged[(tagged.IndexOf(' ', StringComparison.Ordinal) + 1)..]).ToArray();
        var text = await server.CallAsync("get_symbol_source", new() { ["symbolIds"] = containers });

        Assert.Equal(3, containers.Length);
        Assert.DoesNotContain("NOT_RESOLVED", text, StringComparison.Ordinal);
        Assert.Contains("seed - value", text, StringComparison.Ordinal);
        Assert.Contains("operator +(Awkward left, Awkward right)", text, StringComparison.Ordinal);
        Assert.Contains("this.seed = seed", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindUsages_WithSymbolIds_AnswersEachSymbolUnderItsOwnIdLine()
    {
        const string Submit = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)";
        var text = await server.CallAsync("find_usages", new() { ["symbolIds"] = new[] { Submit, "Fixture.Trading.NoSuchType.Nothing" } });
        var single = await server.CallAsync("find_usages", new() { ["symbolId"] = Submit });

        Assert.DoesNotContain("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.StartsWith("1/2 symbols", text, StringComparison.Ordinal);
        Assert.Contains(Submit + "\n" + single.Split('\n')[0], text, StringComparison.Ordinal);
        Assert.Contains("NOT_RESOLVED Fixture.Trading.NoSuchType.Nothing", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_WithElevenPaths_OutlinesTheFirstTenAndNamesTheEleventhInNext()
    {
        string[] paths =
        [
            "src/Fixture.Trading/Awkward.cs", "src/Fixture.Trading/Compactness.cs", "src/Fixture.Trading/Composition.cs",
            "src/Fixture.Trading/InMemoryOrderRepository.cs", "src/Fixture.Trading/IOrderRepository.cs", "src/Fixture.Trading/Localization.cs",
            "src/Fixture.Trading/NullOrderRepository.cs", "src/Fixture.Trading/Order.cs", "src/Fixture.Trading/OrderBook.cs",
            "src/Fixture.Trading/OrderRouter.cs", "src/Fixture.Trading/OrderService.cs",
        ];

        var text = await server.CallAsync("get_file_outline", new() { ["paths"] = paths, ["signatures"] = false });

        Assert.StartsWith("10 files", text, StringComparison.Ordinal);
        Assert.Contains("\nPARTIAL 10 of 11 paths answered, 10 per call", text, StringComparison.Ordinal);
        Assert.Contains("\nnext: get_file_outline paths=[\"src/Fixture.Trading/OrderService.cs\"]", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetSymbolSource_WithMoreIdsThanOneCallAnswers_NamesTheRestInNextRatherThanDroppingThem()
    {
        var ids = Enumerable.Repeat("OrderService.Submit", 20).Append("OrderService.SubmitTwice").ToArray();

        var text = await server.CallAsync("get_symbol_source", new() { ["symbolIds"] = ids, ["comments"] = false });

        Assert.Contains("\nPARTIAL 20 of 21 symbolIds answered, 20 per call", text, StringComparison.Ordinal);
        Assert.Contains("\nnext: get_symbol_source symbolIds=[\"OrderService.SubmitTwice\"]", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindUsages_WithSymbolIds_KeepsTheResolvedFromNameCaveatOfAnIdThatOnlyMatchedByName()
    {
        var text = await server.CallAsync("find_usages", new() { ["symbolIds"] = new[] { "M:Fixture.Trading.OrderService.Submit", "OrderService" } });

        Assert.Contains("resolved from name: M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindUsages_ForAnOverloadedNameWithNoParameterList_AnswersEveryOverloadUnderItsOwnLine()
    {
        var text = await server.CallAsync("find_usages", new() { ["symbolId"] = "Reconciler.Reconcile" });
        var single = await server.CallAsync("find_usages", new() { ["symbolId"] = "M:Fixture.Trading.Reconciler.Reconcile(Fixture.Trading.Order)" });
        var impact = await server.CallAsync("find_usages", new() { ["symbolId"] = "Reconciler.Reconcile", ["impact"] = true });

        Assert.DoesNotContain("AmbiguousSymbol", text, StringComparison.Ordinal);
        Assert.Contains("3 overloads", text, StringComparison.Ordinal);
        Assert.Equal(3, text.Split('\n').Count(line => line.StartsWith("overload Reconciler.Reconcile(", StringComparison.Ordinal)));
        Assert.Contains("overload Reconciler.Reconcile(Order)\n" + single.Split('\n')[0], text, StringComparison.Ordinal);
        Assert.Contains("Reconciler.cs", text, StringComparison.Ordinal);
        Assert.StartsWith("ERROR AmbiguousSymbol", impact, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindUsages_WithSymbolIdsNamingAnOverloadedName_AnswersEveryOverloadUnderThatEntry()
    {
        const string Submit = "M:Fixture.Trading.OrderService.Submit(Fixture.Trading.Order)";
        var text = await server.CallAsync("find_usages", new() { ["symbolIds"] = new[] { "Reconciler.Reconcile", Submit } });
        var single = await server.CallAsync("find_usages", new() { ["symbolId"] = "Reconciler.Reconcile" });
        var impact = await server.CallAsync("find_usages", new() { ["symbolIds"] = new[] { "Reconciler.Reconcile", Submit }, ["impact"] = true });

        Assert.StartsWith("2 symbols\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("NOT_RESOLVED", text, StringComparison.Ordinal);
        Assert.Contains("Reconciler.Reconcile\n" + string.Join('\n', single.Split('\n')[..3]), text, StringComparison.Ordinal);
        Assert.Equal(3, text.Split('\n').Count(line => line.StartsWith("overload Reconciler.Reconcile(", StringComparison.Ordinal)));
        Assert.Contains(Submit + "\n", text, StringComparison.Ordinal);
        Assert.Contains("NOT_RESOLVED Reconciler.Reconcile\nERROR AmbiguousSymbol", impact, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFileOutline_WithContainsCarryingAlternatives_KeepsEveryMemberAnyAlternativeNames()
    {
        var text = await server.CallAsync("get_file_outline", new() { ["path"] = "src/Fixture.Trading/OrderService.cs", ["contains"] = "PendingCount|SubmitTwice|#ctor" });

        Assert.Contains("OrderService.PendingCount", text, StringComparison.Ordinal);
        Assert.Contains("OrderService.SubmitTwice", text, StringComparison.Ordinal);
        Assert.Contains("OrderService.#ctor", text, StringComparison.Ordinal);
        Assert.DoesNotContain(" 0 of ", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_ForABareNameTwoNamespacesDeclare_OutlinesEachTypeUnderItsOwnIdInsteadOfRefusing()
    {
        var text = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "DuplicatedName" });

        Assert.DoesNotContain("AmbiguousSymbol", text, StringComparison.Ordinal);
        Assert.Contains("2 types", text, StringComparison.Ordinal);
        Assert.Contains("type T:Fixture.Trading.Alpha.DuplicatedName", text, StringComparison.Ordinal);
        Assert.Contains("type T:Fixture.Trading.Beta.DuplicatedName", text, StringComparison.Ordinal);
        Assert.Equal(2, text.Split('\n').Count(line => line.StartsWith("DuplicatedName  class public", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task GetTypeOutline_ForANameOnlyMembersShare_StillRefuses()
    {
        var text = await server.CallAsync("get_type_outline", new() { ["symbolId"] = "Submit" });

        Assert.StartsWith("ERROR AmbiguousSymbol", text, StringComparison.Ordinal);
    }
}

using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using ModelContextProtocol.Server;

namespace TerseSharp.Server.Tools;

[McpServerToolType]
public sealed class NavigationTools(ToolContext context, ReplayGate replay)
{
    private static readonly FrozenSet<string> TypeKinds = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "type", "namedtype", "class", "interface", "enum", "struct", "record", "delegate");

    [McpServerTool(Name = "search_symbols", ReadOnly = true)]
    [Description("Find declarations by name across the solution. Supports substring and CamelHump ('OSvc' finds OrderService). queries= searches up to 10 names in ONE call. Replaces one call per name: every record is tagged q1..qN by position, and a symbol several match is ONE record. scope=src or scope=test keeps only the projects of that half, which is how a name the tests declare dozens of times stops burying the one production declaration. path= answers the matches that file declares first and searches the solution only when it declares none; a directory or project name keeps only the declarations under it. Use instead of Grep for anything that is a type or member.")]
    public Task<string> SearchSymbols(
            [Description("Name or CamelHump pattern.")] string? query = null,
            [Description("Optional kind filter: type (any class, struct, record, interface, enum or delegate), class, record, struct, interface, enum, delegate, method, ctor, property, field, event, namespace. Any other kind is refused.")] string? kind = null,
            [Description("Workspace or worktree name.")] string? workspace = null,
            [Description("Max results (50).")] int maxResults = 0,
            [Description("Keep only one half of the solution: src for the production projects, test for the ones that reference a test framework. Empty searches both.")] string? scope = null,
            [Description("File the declarations are expected in, answered first - or a directory or project name, keeping only the declarations under it.")] string? path = null,
            [Description("Several names searched in one call, at most 10, every record tagged q1..qN by position. Combines with query, taken first; Razor components answer query= alone.")] string?[]? queries = null,
            CancellationToken cancellationToken = default)
    {
        var half = scope?.ToLowerInvariant();
        var names = Names(query, queries);

        return (half, SymbolKindFilter.Refusal(kind), names) switch
        {
            (not (null or "" or "src" or "test"), _, _) => Task.FromResult(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"scope='{scope}' is not a known half of the solution"),
                "pass scope=src, scope=test, or leave it empty to search both").Render()),
            (_, { } refusal, _) => Task.FromResult(refusal.Render()),
            (_, _, { IsOk: false } refused) => Task.FromResult(refused.Error!.Render()),
            (_, _, { Value: [var single] }) => context.WithWorkspaceAsync(
                workspace,
                path,
                loaded => SearchAsync(loaded, single, kind, half, Cap(maxResults, 50), path, cancellationToken),
                cancellationToken: cancellationToken),
            _ => context.WithWorkspaceAsync(
                workspace,
                path,
                loaded => SearchManyAsync(loaded, names.Value, new SymbolQuery(kind, half, Cap(maxResults, 50), path), cancellationToken),
                cancellationToken: cancellationToken),
        };
    }

    [McpServerTool(Name = "get_file_outline", ReadOnly = true)]
    [Description("List every type and member of a .cs file with signatures and line ranges, without the bodies. Use instead of Read on a .cs file. Pass paths to outline up to 10 files in ONE response. Replaces one call per file: each is rendered under its own path line and a path that does not resolve is reported inline as NOT_FOUND instead of failing the call. ref= outlines the file as it was at a git ref instead of in the working tree, so the pre-change shape of a file costs an outline rather than the whole text a git show returns; it applies to every paths= entry. An unfiltered outline of a type over 40 members answers its member NAMES grouped by accessibility - no signatures, no positions - which is what contains= or a symbolIds= batch is chosen from; contains= or all=true opens it. parameterNames=false prints parameter types without their names, which is about an eighth of the response.")]
    public Task<string> GetFileOutline(
        [Description("Path to the .cs file.")] string? path = null,
        [Description("Several .cs files outlined in one response, at most 10. Replaces one call per file. Combines with path, which is taken first; a blank entry is refused by name, and entries past the 10th are named in next: rather than dropped.")] string?[]? paths = null,
        [Description("Include member signatures. false gives ids and line ranges only, ~40% cheaper.")] bool signatures = true,
        [Description("short (default) names members as Type.Member(Arg), which every tool accepts; full emits documentation ids.")] string? ids = null,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Also list the file's own using directives, so a new member's header can be written without reading source.")] bool usings = false,
        [Description("Print parameter names alongside their types. Default true; false keeps the types and drops the names.")] bool parameterNames = true,
        [Description("Keep only the members whose name contains this text, case-insensitively, under their declaring type with an 'N of M members' line; | separates alternatives.")] string? contains = null,
        [Description("List every member instead of the first 40 of each type; the default counts the rest.")] bool all = false,
        [Description("Git ref to outline the files at, e.g. main or HEAD~3, instead of shelling out for that revision's text. Applies to every path, and the members are parsed from that revision's own text.")] string? @ref = null,
        CancellationToken cancellationToken = default)
    {
        var combined = PluralPaths.Spill(path, paths, "paths");

        if (!combined.IsOk)
            return Task.FromResult(combined.Error!.Render());

        var spilled = combined.Value;
        var options = new OutlineOptions(signatures, ids ?? "short", usings, parameterNames, contains, all);
        var answer = (@ref, spilled.Taken) switch
        {
            ({ Length: > 0 } reference, [var only]) => context.WithWorkspaceAsync(workspace, only, loaded => RefRead.OutlineAsync(loaded, only, reference, options, cancellationToken), semantic: false, cancellationToken),
            ({ Length: > 0 } reference, var many) => context.WithWorkspaceAsync(workspace, many[0], loaded => RefRead.OutlinesAsync(loaded, many, reference, options, cancellationToken), semantic: false, cancellationToken),
            (_, [var single]) => OutlinedAsync(single, signatures, ids, usings, parameterNames, contains, all, workspace, cancellationToken),
            (_, var many) => OutlinedManyAsync(many, signatures, ids, usings, parameterNames, contains, all, workspace, cancellationToken),
        };

        return PluralPaths.TrailedAsync(answer, spilled.Trailer("get_file_outline", "paths", PluralPaths.Argument("ref", @ref)));
    }

    [McpServerTool(Name = "get_type_outline", ReadOnly = true)]
    [Description("Every member of one type with signatures and line ranges, without the bodies. Pass symbolIds to outline up to 20 types in ONE response. Replaces one call per type; past 20 the rest are named in a PARTIAL next: call. An unfiltered outline lists at most 40 members and counts the rest as 'N of M members - contains= or all=true'. parameterNames=false prints parameter types without their names, which is about an eighth of the response. path= resolves a NAME inside that file first, so a name an outline just printed round-trips even when the solution holds others like it; a full documentation id already addresses one symbol, so path= does not apply to it.")]
    public Task<string> GetTypeOutline(
        [Description("Symbol id of the type.")] string? symbolId = null,
        [Description("Include member signatures. false gives ids and line ranges only.")] bool signatures = true,
        [Description("short (default) names members as Type.Member(Arg), which every tool accepts; full emits documentation ids.")] string? ids = null,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Alias for symbolId.")] string? symbol = null,
        [Description("Print parameter names alongside their types. Default true; false keeps the types and drops the names.")] bool parameterNames = true,
        [Description("File the name lives in. A name is resolved inside it first and only falls back to the solution when the file has no match, and a path naming no document answers DocumentNotFound; a full documentation id ignores it, because it already addresses one symbol.")] string? path = null,
        [Description("Keep only the members whose name contains this text, case-insensitively, with an 'N of M members' line; | separates alternatives.")] string? contains = null,
        [Description("List every member instead of the first 40; the default counts the rest.")] bool all = false,
        [Description("Several types in ONE response, at most 20. Replaces one call per type: each under its own header line, an id that does not resolve reported inline as NOT_RESOLVED.")] string[]? symbolIds = null,
        [Description("Also outline every base class up to System.Object, each under an 'inherited from' line, so an inherited member needs no second call. Default false.")] bool inherited = false,
        CancellationToken cancellationToken = default)
    {
        if (Aliases.Clash(new ParameterSpelling("symbolId", symbolId), new ParameterSpelling("symbol", symbol)) is { } clash)
            return Task.FromResult(clash);

        var requested = Requested(symbolId ?? symbol, symbolIds);
        var format = new OutlineService.TypeOutlineFormat(signatures, ids ?? "short", parameterNames, contains, all, inherited);

        return PluralPaths.TrailedAsync(
            Outlined(requested, symbolIds is { Length: > 0 }, workspace, format, path, cancellationToken),
            BatchTrailer("get_type_outline", requested, PluralPaths.Argument("path", path)));
    }

    [McpServerTool(Name = "get_symbol", ReadOnly = true)]
    [Description("Signature, kind, accessibility, location and XML doc of one symbol. Pass symbolIds to describe several in ONE response. Replaces one call per symbol: each under its own block, an id that does not resolve reported inline as NOT_RESOLVED, and a summary counting the ids that RESOLVED. usages=true answers what the symbol IS in one call instead of an outline-then-source-then-usages chain: the signature plus how many usages it has in src and in tests, how many implementations and XAML sites, and the files it is used in. path= resolves a NAME inside that file first, so a name an outline just printed round-trips even when the solution holds others like it; a full documentation id already addresses one symbol, so path= does not apply to it.")]
    public Task<string> GetSymbol(
        [Description("Symbol id, e.g. M:Trading.OrderService.Submit(Trading.Order).")] string? symbolId = null,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Return the XML documentation verbatim and echo the request. Default false.")] bool verbose = false,
        [Description("Alias for symbolId.")] string? symbol = null,
        [Description("File the name lives in. A name is resolved inside it first and only falls back to the solution when the file has no match, and a path naming no document answers DocumentNotFound; a full documentation id ignores it, because it already addresses one symbol.")] string? path = null,
        [Description("Several symbol ids described in one response. Replaces one call per symbol; an id that does not resolve is reported inline as NOT_RESOLVED rather than failing the call.")] string[]? symbolIds = null,
        [Description("Answer what this symbol IS rather than only its signature: usage counts in src and tests, implementations, XAML sites and the files it is used in. One symbol at a time. Default false.")] bool usages = false,
        CancellationToken cancellationToken = default) =>
        Aliases.Clash(new ParameterSpelling("symbolId", symbolId), new ParameterSpelling("symbol", symbol)) is { } clash
            ? Task.FromResult(clash)
            : usages && symbolIds is not { Length: > 0 }
            ? context.WithSymbolAsync(workspace, symbolId ?? symbol, (loaded, resolved) =>
                ExploreService.ExploreAsync(loaded, resolved, cancellationToken), cancellationToken)
            : Described(Requested(symbolId ?? symbol, symbolIds), symbolIds is { Length: > 0 }, workspace, verbose, path, cancellationToken);

    [McpServerTool(Name = "get_symbol_source", ReadOnly = true)]
    [Description("Return only that member's source text and line range. Use instead of reading the whole file to see one method. A **type** id answers get_type_outline's member list plus a steer to one member instead of the whole class's source, because that is almost never the question; verbose=true returns the type's source. Pass symbolIds to get several members in one response. Replaces one call per member, and each id that does not resolve is reported inline as NOT_RESOLVED rather than failing the call. A name matching 2-5 overloads of one member answers every one under its own overload line instead of AmbiguousSymbol. path= resolves each name inside that file first, so a name an outline just printed round-trips even when the solution holds others like it. ref= returns the members as they were at a git ref; it requires path=, so a pre-change body needs no line range that can clip it. The source is dedented; pass verbose=true for it verbatim, and comments=false to drop the doc comments and inline comments when you are orienting rather than editing - worth about a tenth of the tokens on a documented codebase and nothing on one that carries no comments.")]
    public Task<string> GetSymbolSource(
        [Description("Symbol id of the member.")] string? symbolId = null,
        [Description("Several symbol ids returned in one response. Replaces one call per member; an entry that does not resolve answers NOT_RESOLVED inline rather than failing the call. Past 20, the rest are named in next:.")] string[]? symbolIds = null,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Return the source verbatim, with its original indentation and blank lines. Default false.")] bool verbose = false,
        [Description("Alias for symbolId.")] string? symbol = null,
        [Description("Include doc comments and inline comments. Default true; false drops them, which is the cheap read when you only need the shape.")] bool comments = true,
        [Description("File the names live in. A name is resolved inside it first and only falls back to the solution when the file has no match, and a path naming no document answers DocumentNotFound; a full documentation id ignores it, because it already addresses one symbol.")] string? path = null,
        [Description("Git ref to read the members at, e.g. main. Applies to every id and requires path=; each declaration is resolved from that revision's own text.")] string? @ref = null,
        CancellationToken cancellationToken = default)
    {
        if (Aliases.Clash(new ParameterSpelling("symbolId", symbolId), new ParameterSpelling("symbol", symbol)) is { } clash)
            return Task.FromResult(clash);

        var requested = Requested(symbolId ?? symbol, symbolIds);
        var batched = symbolIds is { Length: > 0 };
        var format = new SourceFormat(verbose, comments);
        var trailer = SymbolTrailer(requested, path, @ref);

        if (@ref is not { Length: > 0 } reference)
            return PluralPaths.TrailedAsync(SourceOf(requested, batched, workspace, format, path, cancellationToken), trailer);

        if (requested is [])
            return Task.FromResult(Errors.Blank("symbolId").Render());

        if (path is not { Length: > 0 } file)
            return Task.FromResult(RefRead.Unaddressed().Render());

        return PluralPaths.TrailedAsync(
            context.WithWorkspaceAsync(
                workspace,
                file,
                loaded => batched
                    ? RefRead.SourcesAsync(loaded, file, reference, new RefRead.SymbolBatch(requested[..Math.Min(requested.Length, MaxBatchedSymbols)], format), cancellationToken)
                    : RefRead.SourceAsync(loaded, file, reference, requested[0], format, cancellationToken),
                semantic: false,
                cancellationToken),
            trailer);
    }

    private Task<string> SourceOf(string[] requested, bool batched, string? workspace, SourceFormat format, string? path, CancellationToken cancellationToken) => requested switch
    {
        [] => Task.FromResult(Errors.Blank("symbolId", "symbol", "symbolIds").Render()),
        _ when context.ReadsAlone(path) => ToolBoundary.RunAsync(() => OutsideSource.MembersAsync(path, requested[..Math.Min(requested.Length, MaxBatchedSymbols)], format, cancellationToken)),
        [var only] when !batched => DeclaredSource.FirstAsync(context, workspace, path is { Length: > 0 } ? new SyntaxRead(only, path, format) : null, () => context.WithSymbolAsync(
            workspace,
            only,
            async (loaded, resolved) => Unwrap(await SourceService.OfSymbolAsync(loaded, resolved, format, cancellationToken).ConfigureAwait(false)),
            cancellationToken,
            path,
            referenced: true,
            unresolved: (loaded, error) => SourceService.OverloadsOrRefusalAsync(loaded, new(only, error, path), format, cancellationToken)), cancellationToken),
        _ => context.WithWorkspaceAsync(
            workspace,
            path,
            loaded => SourceService.OfSymbolsAsync(loaded, requested[..Math.Min(requested.Length, MaxBatchedSymbols)], format, cancellationToken, path),
            cancellationToken: cancellationToken),
    };

    private const int MaxBatchedSymbols = 20;

    private static string[] Requested(string? single, string[]? many) =>
    [
        .. single is { Length: > 0 } ? new[] { single } : [],
        .. (many ?? []).Where(id => id is { Length: > 0 }),
    ];

    [McpServerTool(Name = "find_usages", ReadOnly = true)]
    [Description("Every real reference to a symbol, resolved semantically, one line per file with a src/test marker. Use instead of Grep for a type or member name; comments and unrelated matches are excluded. impact=true answers the blast radius of a rename or a signature change instead: every referencing file with its src/test marker, every XAML site, and every project that would recompile - and with tests=true the test classes that reference it, each as a ready run_tests test= argument. symbolIds=[...] batches 20. Replaces one call per symbol.")]
    public Task<string> FindUsages(
        [Description("Symbol id to find references for.")] string? symbolId = null,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Max results (100, or 200 with impact=true). A cap you pass is taken as your bound; the default one is widened to twice it when that returns the list whole.")] int maxResults = 0,
        [Description("Also name the member each usage sits in, one line per member instead of per file (default false).")] bool containers = false,
        [Description("Alias for symbolId.")] string? symbol = null,
        [Description("Answer the blast radius instead of the reference list: referencing files, XAML sites and every project that would recompile, then up to 5 files git history co-changed with the declaring file in 2+ of the last 200 commits, tagged HEURISTIC co-changed. Default false.")] bool impact = false,
        [Description("With impact=true, also list the test classes that reference this symbol, each as a ready run_tests test= argument. They are the DIRECT references only, so they narrow a run rather than replacing one. Default false.")] bool tests = false,
        [Description("Up to 20 symbol ids, each under its own id line; an unresolved one answers NOT_RESOLVED.")] string[]? symbolIds = null,
        [Description("Keep only one half of the solution: src for the production projects, test for the ones that reference a test framework; how many usages it hid is counted. Not with impact=true. Empty keeps both.")] string? scope = null,
        CancellationToken cancellationToken = default)
    {
        if (Aliases.Clash(new ParameterSpelling("symbolId", symbolId), new ParameterSpelling("symbol", symbol)) is { } clash)
            return Task.FromResult(clash);

        var half = scope is { Length: > 0 } ? scope.ToLowerInvariant() : null;

        if (UsageScopeRefusal(half, scope, impact) is { } refused)
            return Task.FromResult(refused);

        if (symbolIds is { Length: > 0 })
            return UsagesOfManyAsync(Requested(symbolId ?? symbol, symbolIds), workspace, new UsageQuery(maxResults, containers, impact, tests, half), cancellationToken);

        var requested = symbolId ?? symbol;

        return context.WithSymbolAsync(
            workspace,
            requested,
            (loaded, resolved) => SiblingSolutions.NotedAsync(loaded, impact
                ? ImpactAsync(loaded, resolved, Cap(maxResults, 200), tests, cancellationToken)
                : ReferenceService.FindUsagesAsync(loaded, resolved, Cap(maxResults, 100), containers, maxResults > 0, cancellationToken, half), cancellationToken, SearchedName(resolved)),
            cancellationToken,
            unresolved: (loaded, error) => impact
                ? Task.FromResult(error.Render())
                : SiblingSolutions.NotedAsync(
                    loaded,
                    ReferenceService.OverloadsOrRefusalAsync(
                        loaded,
                        new SourceService.AmbiguousRead(requested!, error, null),
                        overload => ReferenceService.FindUsagesAsync(loaded, overload, Cap(maxResults, 100), containers, maxResults > 0, cancellationToken, half),
                        cancellationToken),
                    cancellationToken));
    }

    [McpServerTool(Name = "find_registrations", ReadOnly = true)]
    [Description("Where a type is registered in a dependency-injection container - AddSingleton, AddScoped, AddTransient, keyed and TryAdd variants - with the member each call sits in. Grep cannot answer this when the registration uses an open generic, a factory delegate or an Add* extension method. Says so explicitly when nothing matches, rather than implying the type is unregistered. symbol= and name= are aliases for query=; an empty query lists every registration, and a call carrying none of the three is refused naming all three.")]
    public Task<string> FindRegistrations(
        [Description("Type name to look for, e.g. IOrderRepository. Empty lists every registration.")] string? query = null,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Max results (100).")] int maxResults = 0,
        [Description("Alias for query.")] string? symbol = null,
        [Description("Alias for query.")] string? name = null,
        CancellationToken cancellationToken = default) =>
        (query ?? symbol ?? name) is { } wanted
            ? context.WithWorkspaceAsync(workspace, null, loaded =>
                RegistrationService.RegistrationsAsync(loaded, wanted, Cap(maxResults, 100), cancellationToken),
                cancellationToken: cancellationToken)
            : Task.FromResult(Errors.Blank("query", "symbol", "name").Render());

    [McpServerTool(Name = "list_endpoints", ReadOnly = true)]
    [Description("Every ASP.NET Core endpoint registration in the solution - MapGet, MapPost, MapControllers, MapHub and friends - with the member each sits in. Use instead of grepping Program.cs and every extension method it calls.")]
    public Task<string> ListEndpoints(
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Max results (200).")] int maxResults = 0,
        CancellationToken cancellationToken = default) =>
        context.WithWorkspaceAsync(workspace, null, loaded =>
            RegistrationService.EndpointsAsync(loaded, Cap(maxResults, 200), cancellationToken),
            cancellationToken: cancellationToken);

    [McpServerTool(Name = "find_implementations", ReadOnly = true)]
    [Description("Implementations of an interface or abstract member, and derived types of a base type.")]
    public Task<string> FindImplementations(
        [Description("Symbol id of the interface, abstract member or base type.")] string? symbolId = null,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Max results (100).")] int maxResults = 0,
        [Description("Alias for symbolId.")] string? symbol = null,
        CancellationToken cancellationToken = default) =>
        Aliases.Clash(new ParameterSpelling("symbolId", symbolId), new ParameterSpelling("symbol", symbol)) is { } clash
            ? Task.FromResult(clash)
            : context.WithSymbolAsync(workspace, symbolId ?? symbol, (loaded, resolved) =>
            SiblingSolutions.NotedAsync(loaded, ReferenceService.FindImplementationsAsync(loaded, resolved, Cap(maxResults, 100), cancellationToken), cancellationToken), cancellationToken);

    [McpServerTool(Name = "get_diagnostics", ReadOnly = true)]
    [Description("Compiler diagnostics from the Roslyn compilation, deduplicated. Use instead of parsing dotnet build output. Does not yet run the project's analyzers - use build for those - but applies their DiagnosticSuppressors, as the compiler does. A line folds every position sharing an id and a message, and when it folded any the answer also counts occurrences=N errors=N warnings=N - comparable to an edit's errors= counter when the two cover the same projects. baseRef=HEAD keeps only the diagnostics on lines this working tree ADDED or CHANGED against that ref and folds the rest to one pre-existing count, so a convergence read shows your own errors and not the repository's.")]
    public Task<string> GetDiagnostics(
            [Description("File, directory or glob to scope to.")] string? path = null,
            [Description("Minimum severity: error, warning, info. Default warning.")] string? minSeverity = null,
            [Description("Alias for minSeverity.")] string? severity = null,
            [Description("Workspace or worktree name.")] string? workspace = null,
            [Description("Max results (100).")] int maxResults = 0,
            [Description("Report only diagnostics on a line the working tree added or changed against this git ref, e.g. HEAD or main, folding the rest to one pre-existing count. A file git does not track counts whole. Empty reports every diagnostic in scope.")] string? baseRef = null,
            CancellationToken cancellationToken = default) =>
            Aliases.Clash(new ParameterSpelling("minSeverity", minSeverity), new ParameterSpelling("severity", severity)) is { } clash
            ? Task.FromResult(clash)
            : replay.ReplayedAsync(
                "get_diagnostics",
                ReplayGate.GitKeyed(ReplayGate.Key("get_diagnostics", path, minSeverity, severity, workspace, maxResults.ToString(CultureInfo.InvariantCulture), baseRef),
                baseRef, false), force: false,
                () => context.WithWorkspaceAsync(workspace, DiagnosticPathScope.Hint(path), async loaded =>
                {
                    var (touched, error) = await AnalysisTools.TouchedAsync(loaded.Root, baseRef, cancellationToken).ConfigureAwait(false);

                    return error is { } failure
                        ? failure.Render()
                        : await DiagnosticsService.CollectAsync(
                            loaded,
                            new DiagnosticsRequest(path, Severity(minSeverity ?? severity), Cap(maxResults, 100), touched, baseRef ?? string.Empty),
                            cancellationToken).ConfigureAwait(false);
                },
                    cancellationToken: cancellationToken),
                cancellationToken);

    private static async Task<string> SearchAsync(
            LoadedWorkspace workspace,
            string query,
            string? kind,
            string? scope,
            int maxResults,
            string? path,
            CancellationToken cancellationToken)
    {
        var target = await ScopedFileAsync(workspace, path, cancellationToken).ConfigureAwait(false);

        if (!target.IsOk)
            return target.Error!.Render();

        var found = await SymbolSearch.FindAsync(workspace, new SymbolSearchRequest(query, kind, scope, maxResults) { FoldTests = true, InFile = target.Value.File, Under = target.Value.Under?.Under, Indexed = true }, cancellationToken).ConfigureAwait(false);

        if (target.Value.Under is { } within && found.Total is 0)
            return Unmatched(query, within.Label);

        var components = found.Scoped
            ? []
            : await RazorUsageService.DeclarationsAsync(workspace, query, cancellationToken).ConfigureAwait(false);

        var declared = scope is "test" ? 0 : components.Count;
        var unscoped = target.Value.File is { Length: > 0 } && !found.Scoped;

        if (declared + found.Total is 0)
            return await NoneAsync(workspace, query, kind, scope, maxResults, unscoped, cancellationToken).ConfigureAwait(false);

        var budget = ResultCap.Shown(declared + found.Total, maxResults);
        var shownComponents = Math.Min(declared, budget);
        var shownSymbols = Math.Min(found.Ranked.Count, budget - shownComponents);
        var response = new ResponseBuilder("search_symbols", query);

        response.Summary(shownComponents + shownSymbols, declared + found.Total, "symbols", "kind=, scope=, path= or maxResults=");

        if (unscoped)
            response.Note(FellBack);

        if (target.Value.Under is { } under)
            response.Note(Within(under.Label));

        if (!found.TotalIsExact)
            response.Note("WARNING total counts duplicate declarations across projects; narrow query= for an exact count");

        if (found.Withheld > 0)
            response.Note(string.Create(CultureInfo.InvariantCulture, $"{found.Withheld} more in test projects - scope=test"));

        if (SymbolSearch.UngeneratedNote(found.Ungenerated) is { } ungenerated)
            response.Note(ungenerated);

        foreach (var component in components.Take(shownComponents))
            response.Line(RazorUsageService.Describe(component));

        foreach (var symbol in found.Ranked.Take(shownSymbols))
            response.Line(Describe(workspace, symbol));

        return response.ToString();
    }

    private static DiagnosticSeverity Severity(string? minSeverity) => minSeverity?.ToLowerInvariant() switch
    {
        "error" => DiagnosticSeverity.Error,
        "info" or "suggestion" => DiagnosticSeverity.Info,
        "hidden" => DiagnosticSeverity.Hidden,
        _ => DiagnosticSeverity.Warning,
    };

    internal static int Cap(int requested, int fallback) => requested <= 0 ? fallback : Math.Min(requested, MaxCap);

    internal static string Unwrap(Result<string> result) => result.IsOk ? result.Value! : result.Error!.Render();

    private static string Describe(LoadedWorkspace workspace, ISymbol symbol)
    {
        var described = SymbolFormat.Describe(symbol);
        var detail = string.Equals(described, symbol.Name, StringComparison.Ordinal)
            ? SymbolFormat.Kind(symbol)
            : string.Create(CultureInfo.InvariantCulture, $"{SymbolFormat.Kind(symbol)} {described}");

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{SymbolFormat.Location(workspace.Root, symbol)}  EXACT {SymbolId.From(symbol)}  {detail}");
    }

    private Task<string> OutlinedAsync(
        string path,
        bool signatures,
        string? ids,
        bool usings,
        bool parameterNames,
        string? contains,
        bool all,
        string? workspace,
        CancellationToken cancellationToken) => context.ReadsAlone(path)
        ? ToolBoundary.RunAsync(async () => Unwrap(await OutsideSource.OutlineAsync(path, (label, text) => OutlineService.FromText(label, text, signatures, ids ?? "short", usings, parameterNames, contains, all), cancellationToken).ConfigureAwait(false)))
        : context.WithWorkspaceAsync(
            workspace,
            path,
            async loaded => Unwrap(await OutlineService.FileAsync(
                loaded, path, signatures, ids ?? "short", usings, cancellationToken, parameterNames, contains, all).ConfigureAwait(false)),
            cancellationToken: cancellationToken);

    private async Task<string> OutlinedManyAsync(
        ImmutableArray<string> paths,
        bool signatures,
        string? ids,
        bool usings,
        bool parameterNames,
        string? contains,
        bool all,
        string? workspace,
        CancellationToken cancellationToken)
    {
        var response = new ResponseBuilder("get_file_outline", string.Empty);
        var answered = 0;

        foreach (var path in paths)
        {
            var answer = await OutlinedAsync(path, signatures, ids, usings, parameterNames, contains, all, workspace, cancellationToken).ConfigureAwait(false);

            answered += answer.StartsWith("ERROR", StringComparison.Ordinal) ? 0 : 1;
            response.Line(Outlined(path, answer));
        }

        return response.Answered(answered, paths.Length, "files").ToString();
    }

    internal static string Outlined(string path, string answer) => answer.StartsWith("ERROR", StringComparison.Ordinal)
        ? string.Create(CultureInfo.InvariantCulture, $"{(answer.Contains("DocumentNotFound", StringComparison.Ordinal) ? "NOT_FOUND" : "FAILED")} {path}\n{answer}")
        : string.Create(CultureInfo.InvariantCulture, $"{path}\n{answer}");

    private static async Task<string> ReferencedAsync(
        LoadedWorkspace workspace,
        string query,
        string? kind,
        int maxResults,
        CancellationToken cancellationToken)
    {
        var cap = Cap(maxResults, 100);
        var matches = await MetadataSearch.FindOfKindAsync(workspace, query, kind, cap, cancellationToken).ConfigureAwait(false);
        var response = new ResponseBuilder("search_symbols", query);

        response.Summary(matches.Found.Count, matches.Total, "symbols", "a narrower query= or maxResults=");

        if (matches.Total > 0)
            response.Note("from referenced assemblies - no source declaration matched; the name must match exactly");

        foreach (var type in matches.Found)
        {
            response.Line(string.Create(
                CultureInfo.InvariantCulture,
                $"{MetadataSearch.Origin(type)}  EXACT {SymbolId.From(type).Value}  {SymbolFormat.Kind(type)} {SymbolFormat.Accessibility(type)} {SymbolFormat.Describe(type)}"));
        }

        return response.ToString();
    }

    private static string? Declined(string query, string? kind, string? scope)
    {
        if (Undeliverable(kind, scope) is not { } reason)
            return null;

        var response = new ResponseBuilder("search_symbols", query);

        response.Summary(0, 0, "symbols");
        response.Note(reason);

        return response.ToString();
    }

    private static string? Undeliverable(string? kind, string? scope) => (NamesAType(kind), scope) switch
    {
        (false, _) => string.Create(
            CultureInfo.InvariantCulture,
            $"no source declaration matched, and the referenced-assembly fallback holds types only, so it cannot answer kind={kind} - drop kind= to search them"),
        (_, { Length: > 0 }) => string.Create(
            CultureInfo.InvariantCulture,
            $"no source declaration matched, and a referenced assembly is neither src nor test, so scope={scope} excludes the fallback - drop scope= to search referenced assemblies"),
        _ => null,
    };

    private static bool NamesAType(string? kind) => string.IsNullOrWhiteSpace(kind) || TypeKinds.Contains(kind);

    private static async Task<Result<SearchTarget>> ScopedFileAsync(LoadedWorkspace workspace, string? path, CancellationToken cancellationToken)
    {
        if (path is not { Length: > 0 })
            return Result.Ok(default(SearchTarget));

        if (DocumentLookup.Find(workspace, path) is { } document)
            return Result.Ok(new SearchTarget(document.FilePath, null));

        if (SearchScope.Resolve(workspace, path) is { } under)
            return Result.Ok(new SearchTarget(null, under));

        var missing = await MissingDocument.ReadAsync(workspace, path, cancellationToken).ConfigureAwait(false);

        return Result.Fail<SearchTarget>(SearchScope.Closest(workspace, path) is { } closest
            ? new TerseError(missing.Code, missing.Message, string.Create(CultureInfo.InvariantCulture, $"{missing.Remedy}; path= also takes a directory under the root or a project name - the closest project is {closest}"))
            : missing);
    }

    private const string FellBack = "NOTE path= declared no match - the whole solution was searched";

    private static async Task<string> NoneAsync(
            LoadedWorkspace workspace,
            string query,
            string? kind,
            string? scope,
            int maxResults,
            bool unscoped,
            CancellationToken cancellationToken)
    {
        if (Declined(query, kind, scope) is { } refusal)
            return refusal;

        var referenced = await ReferencedAsync(workspace, query, kind, maxResults, cancellationToken).ConfigureAwait(false);

        return unscoped ? referenced + "\n" + FellBack : referenced;
    }

    internal const int MaxCap = 1000;

    private Task<string> Outlined(
            string[] requested,
            bool batched,
            string? workspace,
            OutlineService.TypeOutlineFormat format,
            string? path,
            CancellationToken cancellationToken) => requested switch
            {
                [] => Task.FromResult(Errors.Blank("symbolId", "symbol", "symbolIds").Render()),
                [var only] when !batched => context.WithSymbolAsync(workspace, only, async (loaded, resolved) =>
                Unwrap(await InheritedOutline.WithBasesAsync(loaded, resolved, format, cancellationToken).ConfigureAwait(false)),
                cancellationToken,
                path,
                referenced: true,
                unresolved: (loaded, error) => InheritedOutline.AmbiguousOrRefusalAsync(loaded, new(only, error, path), format, cancellationToken)),
                _ => context.WithWorkspaceAsync(
                workspace,
                path,
                loaded => OutlineService.TypesAsync(loaded, requested[..Math.Min(requested.Length, MaxBatchedSymbols)], format, path, cancellationToken),
                cancellationToken: cancellationToken),
            };

    private Task<string> Described(string[] requested, bool batched, string? workspace, bool verbose, string? path, CancellationToken cancellationToken) => requested switch
    {
        [] => Task.FromResult(Errors.Blank("symbolId", "symbol", "symbolIds").Render()),
        [var only] when !batched => context.WithSymbolAsync(workspace, only, (loaded, resolved) =>
            Task.FromResult(SourceService.Describe(loaded.Root, resolved, verbose)), cancellationToken, path, referenced: true),
        _ => context.WithWorkspaceAsync(
            workspace,
            path,
            loaded => SourceService.DescribeManyAsync(loaded, requested[..Math.Min(requested.Length, MaxBatchedSymbols)], verbose, path, cancellationToken),
            cancellationToken: cancellationToken),
    };

    private readonly record struct SymbolQuery(string? Kind, string? Scope, int MaxResults, string? Path);

    private static Result<ImmutableArray<string>> Names(string? query, string?[]? queries) =>
            query is { Length: > 0 } || queries is { Length: > 0 }
                ? PluralPaths.Combine(query, queries, "queries")
                : Result.Fail<ImmutableArray<string>>(Errors.Blank("query", "queries"));

    private static async Task<string> SearchManyAsync(LoadedWorkspace workspace, ImmutableArray<string> queries, SymbolQuery shape, CancellationToken cancellationToken)
    {
        var target = await ScopedFileAsync(workspace, shape.Path, cancellationToken).ConfigureAwait(false);

        if (!target.IsOk)
            return target.Error!.Render();

        var found = await Task.WhenAll(queries.Select(query => SymbolSearch.FindAsync(workspace, new SymbolSearchRequest(query, shape.Kind, shape.Scope, shape.MaxResults) { FoldTests = true, InFile = target.Value.File, Under = target.Value.Under?.Under, Indexed = true }, cancellationToken))).ConfigureAwait(false);
        var rendered = RenderedMany(workspace, queries, found, shape.MaxResults, target.Value.File is { Length: > 0 });
        var noted = SymbolSearch.UngeneratedNote(found.Max(matches => matches.Ungenerated)) is { } note ? rendered + "\n" + note : rendered;

        return target.Value.Under is { } under ? noted + "\n" + Within(under.Label) : noted;
    }

    private static string RenderedMany(LoadedWorkspace workspace, ImmutableArray<string> queries, SymbolMatches[] found, int maxResults, bool inFile)
    {
        var tagged = Tagged(found);
        var shown = Math.Min(tagged.Count, ResultCap.Shown(tagged.Count, maxResults));
        var response = new ResponseBuilder("search_symbols", string.Join(", ", queries));

        response.Summary(shown, tagged.Count, "symbols", "queries=, kind=, scope=, path= or maxResults=");
        Clipped(response, found);

        if (inFile)
            FellBackEach(response, queries, found);

        foreach (var (symbol, tags) in tagged.Take(shown))
            response.Line(string.Create(CultureInfo.InvariantCulture, $"{tags} {Describe(workspace, symbol)}"));

        return response.ToString();
    }

    private static void Clipped(ResponseBuilder response, SymbolMatches[] found)
    {
        for (var query = 0; query < found.Length; query++)
        {
            if (found[query].Total > found[query].Ranked.Count)
                response.Note(string.Create(CultureInfo.InvariantCulture, $"q{query + 1} matched {found[query].Total}, listed {found[query].Ranked.Count} - narrow it, or search it alone"));
        }
    }

    private static List<(ISymbol Symbol, string Tags)> Tagged(SymbolMatches[] found)
    {
        var tags = new Dictionary<ISymbol, string>(SymbolEqualityComparer.Default);
        var order = new List<ISymbol>();

        for (var query = 0; query < found.Length; query++)
            Tag(tags, order, found[query].Ranked, query + 1);

        return order.ConvertAll(symbol => (symbol, tags[symbol]));
    }

    private static void Tag(Dictionary<ISymbol, string> tags, List<ISymbol> order, IReadOnlyList<ISymbol> symbols, int query)
    {
        foreach (var symbol in symbols)
        {
            if (tags.TryGetValue(symbol, out var tag))
            {
                tags[symbol] = string.Create(CultureInfo.InvariantCulture, $"{tag},q{query}");
                continue;
            }

            tags[symbol] = string.Create(CultureInfo.InvariantCulture, $"q{query}");
            order.Add(symbol);
        }
    }

    private static void FellBackEach(ResponseBuilder response, ImmutableArray<string> queries, SymbolMatches[] found)
    {
        for (var index = 0; index < found.Length; index++)
        {
            if (!found[index].Scoped)
                response.Note(string.Create(CultureInfo.InvariantCulture, $"NOTE q{index + 1} '{queries[index]}': path= declared no match - the whole solution was searched"));
        }
    }

    private static Task<string> ImpactAsync(LoadedWorkspace loaded, ISymbol resolved, int maxResults, bool tests, CancellationToken cancellationToken) =>
        ExploreService.ImpactAsync(loaded, resolved, maxResults, tests, CoChangeLogAsync(loaded.Root, Declaring(loaded.Root, resolved), cancellationToken), cancellationToken);

    private static async Task<string> CoChangeLogAsync(string root, string[] declaring, CancellationToken cancellationToken)
    {
        if (declaring.Length is 0)
            return string.Empty;

        return await GitRunner.ReadAsync(root, CoChange.LogArguments(declaring), cancellationToken).ConfigureAwait(false) is { IsOk: true, Value: { } log } ? log : string.Empty;
    }

    private static string[] Declaring(string root, ISymbol symbol) =>
        [.. symbol.Locations.Where(location => location.IsInSource).Select(location => PositionFormat.Relative(root, location.SourceTree!.FilePath).Replace('\\', '/')).Distinct(StringComparer.Ordinal)];

    private readonly record struct UsageQuery(int MaxResults, bool Containers, bool Impact, bool Tests, string? Scope = null);

    private Task<string> UsagesOfManyAsync(string[] requested, string? workspace, UsageQuery query, CancellationToken cancellationToken) => requested switch
    {
        [] => Task.FromResult(Errors.Blank("symbolId", "symbol", "symbolIds").Render()),
        { Length: > MaxBatchedSymbols } => Task.FromResult(Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"'symbolIds' carried {requested.Length} entries, at most {MaxBatchedSymbols} are answered in one call"),
            string.Create(CultureInfo.InvariantCulture, $"send at most {MaxBatchedSymbols} per call")).Render()),
        _ => context.WithWorkspaceAsync(
            workspace,
            null,
            loaded => SiblingSolutions.NotedAsync(loaded, UsagesEachAsync(loaded, requested, query, cancellationToken), cancellationToken),
            cancellationToken: cancellationToken),
    };

    private static async Task<string> UsagesEachAsync(LoadedWorkspace loaded, string[] requested, UsageQuery query, CancellationToken cancellationToken)
    {
        var response = new ResponseBuilder("find_usages", string.Empty);
        var answered = 0;

        foreach (var id in requested)
        {
            var (line, resolved) = await UsageEntryAsync(loaded, id, query, cancellationToken).ConfigureAwait(false);

            response.Line(line);
            answered += resolved ? 1 : 0;
        }

        return response.Answered(answered, requested.Length, "symbols").ToString();
    }

    private static async Task<(string Line, bool Resolved)> UsageEntryAsync(LoadedWorkspace loaded, string id, UsageQuery query, CancellationToken cancellationToken)
    {
        var noted = await SymbolLookup.ResolveNotedAsync(loaded, id, null, cancellationToken, referenced: true).ConfigureAwait(false);

        if (noted.Symbol is not { IsOk: true, Value: { } symbol })
        {
            return await ReferenceService.UnresolvedBatchEntryAsync(
                loaded,
                new SourceService.AmbiguousRead(id, noted.Symbol.Error!, null),
                query.Impact ? null : (ISymbol overload) => ReferenceService.FindUsagesAsync(loaded, overload, Cap(query.MaxResults, 100), query.Containers, query.MaxResults > 0, cancellationToken, query.Scope),
                cancellationToken).ConfigureAwait(false);
        }

        var answer = query.Impact
            ? await ImpactAsync(loaded, symbol, Cap(query.MaxResults, 200), query.Tests, cancellationToken).ConfigureAwait(false)
            : await ReferenceService.FindUsagesAsync(loaded, symbol, Cap(query.MaxResults, 100), query.Containers, query.MaxResults > 0, cancellationToken, query.Scope).ConfigureAwait(false);

        return (noted.Note is { Length: > 0 } note ? string.Concat(id, "\n", answer, "\n", note) : string.Concat(id, "\n", answer), true);
    }

    private static string SymbolTrailer(string[] requested, string? path, string? reference) => requested.Length <= MaxBatchedSymbols
        ? string.Empty
        : PluralPaths.Trailer("get_symbol_source", "symbolIds", MaxBatchedSymbols, requested[MaxBatchedSymbols..], PluralPaths.Argument("path", path) + PluralPaths.Argument("ref", reference));

    private readonly record struct SearchTarget(string? File, SearchScope? Under);

    private static string Within(string label) => string.Create(CultureInfo.InvariantCulture, $"scope path={label}: only the declarations under it were searched");

    private static string Unmatched(string query, string label)
    {
        var response = new ResponseBuilder("search_symbols", query);

        response.Summary(0, 0, "symbols");
        response.Note(string.Create(CultureInfo.InvariantCulture, $"no declaration under {label} matched - drop path= to search the whole solution"));

        return response.ToString();
    }

    private static string BatchTrailer(string tool, string[] requested, string extra) => requested.Length <= MaxBatchedSymbols
        ? string.Empty
        : PluralPaths.Trailer(tool, "symbolIds", MaxBatchedSymbols, requested[MaxBatchedSymbols..], extra);

    private static string? UsageScopeRefusal(string? half, string? scope, bool impact) => (half, impact) switch
    {
        (null, _) => null,
        (not ("src" or "test"), _) => Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"scope='{scope}' is not a known half of the solution"),
            "pass scope=src, scope=test, or leave it empty to keep both").Render(),
        (_, true) => Errors.Invalid(
            "scope= filters the reference list, and impact=true already marks every file src or test",
            "drop scope= with impact=true, or drop impact=true").Render(),
        _ => null,
    };

    private static string SearchedName(ISymbol symbol) =>
        symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor ? constructor.ContainingType.Name : symbol.Name;
}

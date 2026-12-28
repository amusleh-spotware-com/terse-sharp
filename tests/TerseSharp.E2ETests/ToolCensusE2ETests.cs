using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Server;
using TerseSharp.Server;

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class ToolCensusE2ETests(TerseServerFixture server)
{
    [Fact]
    public async Task EveryAdvertisedTool_IsProbedOrExemptWithAWrittenReason()
    {
        var accounted = ToolHappyPathE2ETests.Accounted();
        var missing = (await Advertised()).Where(name => !accounted.Contains(name)).ToArray();

        Assert.True(
            missing.Length is 0,
            "no probe and no written exemption for: " + string.Join(", ", missing));
    }

    [Fact]
    public async Task NoExemptionSurvivesTheToolItNames()
    {
        var advertised = (await Advertised()).ToHashSet(StringComparer.Ordinal);
        var stale = ToolCensus.HappyPathExempt
            .Concat(ToolCensus.RobustnessExcluded)
            .Select(exemption => exemption.Tool)
            .Concat(ToolCensus.VerdictPrefixed.Select(verdict => verdict.Tool))
            .Concat(ToolCensus.BudgetOverrides.Select(budget => budget.Tool))
            .Where(tool => !advertised.Contains(tool))
            .ToArray();

        Assert.True(stale.Length is 0, "exempted but no longer advertised: " + string.Join(", ", stale));
    }

    [Fact]
    public void EveryExemptionCarriesAReasonAndTheSetOnlyEverShrinks()
    {
        var reasons = ToolCensus.HappyPathExempt
            .Concat(ToolCensus.RobustnessExcluded)
            .Select(exemption => (exemption.Tool, exemption.Reason))
            .Concat(ToolCensus.VerdictPrefixed.Select(verdict => (verdict.Tool, verdict.Reason)))
            .Concat(ToolCensus.BudgetOverrides.Select(budget => (budget.Tool, budget.Reason)));

        Assert.All(reasons, entry => Assert.True(
            entry.Reason.Length >= 40,
            entry.Tool + " is exempt without a written reason"));

        Assert.True(
            ToolCensus.HappyPathExempt.Length <= ToolCensus.MaxHappyPathExemptions,
            $"the happy-path exemption set is a ratchet: {ToolCensus.HappyPathExempt.Length} > {ToolCensus.MaxHappyPathExemptions}");

        Assert.True(
            ToolCensus.RobustnessExcluded.Length <= ToolCensus.MaxRobustnessExclusions,
            $"the robustness exclusion set is a ratchet: {ToolCensus.RobustnessExcluded.Length} > {ToolCensus.MaxRobustnessExclusions}");

        Assert.True(
            ToolCensus.VerdictPrefixed.Length <= ToolCensus.MaxVerdictPrefixes,
            $"the verdict-prefix set is a ratchet: {ToolCensus.VerdictPrefixed.Length} > {ToolCensus.MaxVerdictPrefixes}");

        Assert.True(
            ToolCensus.BudgetOverrides.Length <= ToolCensus.MaxBudgetOverrides,
            $"the budget-override set is a ratchet: {ToolCensus.BudgetOverrides.Length} > {ToolCensus.MaxBudgetOverrides}");
    }

    [Fact]
    public async Task EveryProcessSpawningTool_AnswersASuccessWithoutAHeaderAndWithinItsBudget()
    {
        foreach (var probe in ToolCensus.ProcessProbes)
        {
            var text = await server.CallAsync(probe.Tool, probe.Arguments);

            Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
            Assert.False(
                ToolCensus.OpensWithItsOwnName(probe.Tool, text),
                probe.Tool + " opened its response with its own name\n" + text);
            Assert.True(
                ToolCensus.Tokens(text) <= ToolCensus.Budget(probe.Tool),
                string.Create(CultureInfo.InvariantCulture, $"{probe.Tool}={ToolCensus.Tokens(text)}/{ToolCensus.Budget(probe.Tool)}\n{ToolCensus.BudgetProbe}\n{text}"));
        }
    }

    [Fact]
    public async Task EveryVerdictPrefixedTool_StillAnswersWithTheVerdictItIsExemptFor()
    {
        foreach (var verdict in ToolCensus.VerdictPrefixed)
        {
            var text = await server.CallAsync(verdict.Tool, verdict.Arguments);

            var lines = text.Split('\n');

            Assert.StartsWith(verdict.Prefix, lines[0], StringComparison.Ordinal);
            Assert.All(lines.Skip(1), line => Assert.True(ToolCensus.IsFraming(line), verdict.Tool + ": " + line));
        }
    }

    [Fact]
    public async Task EveryProbedReadTool_StaysWithinItsTokenBudget()
    {
        var over = new List<string>();
        var probed = 0;

        foreach (var (tool, arguments, _) in ToolHappyPathE2ETests.Cases.Where(Reads))
        {
            var text = await server.CallAsync(tool, arguments);

            probed++;

            if (ToolCensus.Tokens(text) > ToolCensus.Budget(tool))
                over.Add(string.Create(CultureInfo.InvariantCulture, $"{tool}={ToolCensus.Tokens(text)}/{ToolCensus.Budget(tool)}"));
        }

        Assert.True(probed >= 40, $"only {probed} read tools were budgeted");
        Assert.True(over.Count is 0, "over budget: " + string.Join(", ", over) + "\n" + ToolCensus.BudgetProbe);
    }

    private static bool Reads((string Tool, Dictionary<string, object?> Arguments, string Expect) probe) =>
        !probe.Arguments.ContainsKey("dryRun");

    private async Task<string[]> Advertised() =>
        [.. (await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken)).Select(tool => tool.Name)];

    [Fact]
    public async Task EveryWorkedExample_NamesAnAdvertisedToolAndOnlyParametersThatToolDeclares()
    {
        var tools = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var declared = tools.ToDictionary(tool => tool.Name, Parameters, StringComparer.Ordinal);
        var faults = new List<string>();

        foreach (var name in ToolExamples.Tools)
        {
            if (!declared.TryGetValue(name, out var accepted))
            {
                faults.Add(name + " is not advertised");
                continue;
            }

            var example = ToolExamples.For(name);
            faults.AddRange(Keys(example, name).Where(key => !accepted.Contains(key)).Select(key => name + " names " + key));

            if (!example.StartsWith(name + " ", StringComparison.Ordinal))
                faults.Add(name + " does not open with its own tool name");
        }

        Assert.True(faults.Count is 0, string.Join("; ", faults));
    }

    [Fact]
    public async Task EveryToolWithAWorkedExample_CarriesItInTheRemedyOfARejectedCall()
    {
        var tools = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var demanding = tools.Where(tool => Demands(tool) is not 0).Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);
        var probed = ToolExamples.Tools.Where(demanding.Contains).ToArray();
        var missing = new List<string>();

        Assert.NotEmpty(probed);

        foreach (var name in probed)
        {
            var response = await server.CallAsync(name, []);

            if (!response.Contains("example: " + ToolExamples.For(name), StringComparison.Ordinal))
                missing.Add(name);
        }

        Assert.True(
            missing.Count is 0,
            "no worked example reached the remedy of: " + string.Join(", ", missing));
    }
    private static HashSet<string> Parameters(McpClientTool tool)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        if (tool.ProtocolTool.InputSchema.TryGetProperty("properties", out var properties)
            && properties.ValueKind is JsonValueKind.Object)
        {
            foreach (var property in properties.EnumerateObject())
                names.Add(property.Name);
        }

        return names;
    }

    private static IEnumerable<string> Keys(string example, string tool) => example[(tool.Length + 1)..]
        .Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Where(token => token.Contains('=', StringComparison.Ordinal))
        .Select(token => token[..token.IndexOf('=', StringComparison.Ordinal)])
        .Where(key => key.Length > 0 && char.IsLetter(key[0]));

    private static int Demands(McpClientTool tool) =>
        tool.ProtocolTool.InputSchema.TryGetProperty("required", out var required)
        && required.ValueKind is JsonValueKind.Array
            ? required.GetArrayLength()
            : 0;

    private const string Replaces = "Replaces Bash ";

    private static readonly string[] Drivers = ["git", "dotnet", "msbuild"];

    private static string[] Shell(string description) =>
        description.StartsWith(Replaces, StringComparison.Ordinal)
            ? description[Replaces.Length..].Split('.')[0].Split(" and ", StringSplitOptions.TrimEntries)
            : [];

    [Fact]
    public async Task EveryToolThatAdvertisesItReplacesAShellCommand_IsDeniedByTheGuard()
    {
        var tools = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var replaced = tools.SelectMany(tool => Shell(tool.Description ?? string.Empty)).ToArray();
        var allowed = replaced
            .Where(command => !ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }).Denied)
            .ToArray();
        var unknown = replaced
            .Where(command => !Drivers.Contains(
                command.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty,
                StringComparer.Ordinal))
            .ToArray();

        Assert.True(
            replaced.Length >= ToolCensus.MinShellReplacements,
            $"the enrolled shell-command set is a ratchet: {replaced.Length} < {ToolCensus.MinShellReplacements} - a description lost its 'Replaces Bash ' prefix and the tool is no longer census-gated");

        Assert.True(
            unknown.Length is 0,
            "extracted from a 'Replaces Bash ' description but does not start with a known driver, so the census is reading prose rather than a command: "
            + string.Join(", ", unknown));

        Assert.True(
            allowed.Length is 0,
            "advertised as replaced by a tool, but terse guard still allows it in Bash: " + string.Join(", ", allowed));
    }

    [Fact]
    public async Task EveryToolInTheCoreProfile_IsAToolTheServerAdvertises()
    {
        var advertised = (await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken))
            .Select(tool => tool.Name)
            .ToHashSet(StringComparer.Ordinal);

        var missing = ToolProfile.CoreTools.Where(name => !advertised.Contains(name)).ToArray();

        Assert.True(
            missing.Length is 0,
            "named by the core tool profile but not advertised by the server, so the profile would hide it forever: "
            + string.Join(", ", missing));

        Assert.True(ToolProfile.CoreTools.Count < advertised.Count, "the core profile must be a proper subset of the surface");
    }

    [Fact]
    public async Task NoTwoAdvertisedTools_DescribeThemselvesNearlyIdentically()
    {
        var surface = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var described = surface.Select(tool => (tool.Name, Words: ToolCensus.Words(tool.Description ?? string.Empty))).ToArray();
        var similar = new List<string>();
        var pairs = 0;

        for (var first = 0; first < described.Length; first++)
        {
            for (var second = first + 1; second < described.Length; second++)
            {
                pairs++;

                var score = ToolCensus.Overlap(described[first].Words, described[second].Words);

                if (score >= ToolCensus.RedundancyThreshold && !ToolCensus.SimilarByDesign(described[first].Name, described[second].Name))
                    similar.Add(string.Create(CultureInfo.InvariantCulture, $"{described[first].Name}~{described[second].Name}={score:F2}"));
            }
        }

        Assert.True(pairs > 1000, "the pairwise sweep saw too few pairs to be a census");
        Assert.True(
            similar.Count is 0,
            "advertised tools whose descriptions overlap past the redundancy threshold: " + string.Join(", ", similar));
    }

    [Fact]
    public async Task EverySimilarByDesignPair_StillNamesTwoAdvertisedTools()
    {
        var advertised = (await Advertised()).ToHashSet(StringComparer.Ordinal);
        var stale = ToolCensus.SimilarByDesignPairs
            .Where(pair => !advertised.Contains(pair.First) || !advertised.Contains(pair.Second))
            .Select(pair => pair.First + "~" + pair.Second)
            .ToArray();

        Assert.True(stale.Length is 0, "similar-by-design pairs naming a tool the server no longer advertises: " + string.Join(", ", stale));
        Assert.True(
            ToolCensus.SimilarByDesignPairs.Length <= ToolCensus.MaxSimilarByDesignPairs,
            "the similar-by-design set may only shrink");
        Assert.DoesNotContain(ToolCensus.SimilarByDesignPairs, pair => pair.Reason.Length is 0);
    }

    [Fact]
    public async Task EveryAdvertisedSchema_DeclaresExactlyTheParametersItsToolMethodDeclares()
    {
        var tools = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var methods = ToolMethods();
        var divergent = new List<string>();

        foreach (var tool in tools.Where(candidate => methods.ContainsKey(candidate.Name)))
        {
            var advertised = Properties(tool.JsonSchema);
            var declared = Parameters(methods[tool.Name]);

            if (!advertised.SetEquals(declared))
                divergent.Add(tool.Name + " advertises [" + Listed(advertised) + "] but declares [" + Listed(declared) + "]");
        }

        Assert.True(methods.Count >= 50, "the reflected tool-method set went vacuous: " + methods.Count);
        Assert.True(
            divergent.Count is 0,
            "the advertised schema and the reflected parameters must stay equal, or terse call refuses a different set from the server: "
            + string.Join(" | ", divergent));
    }

    private static Dictionary<string, MethodInfo> ToolMethods()
    {
        var methods = new Dictionary<string, MethodInfo>(StringComparer.Ordinal);

        foreach (var type in typeof(ToolGuard).Assembly.GetTypes().Where(candidate => candidate.GetCustomAttribute<McpServerToolTypeAttribute>() is not null))
        {
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            {
                if (method.GetCustomAttribute<McpServerToolAttribute>()?.Name is { Length: > 0 } name)
                    methods[name] = method;
            }
        }

        return methods;
    }

    private static HashSet<string> Properties(JsonElement schema) =>
        schema.TryGetProperty("properties", out var properties) && properties.ValueKind is JsonValueKind.Object
            ? [.. properties.EnumerateObject().Select(property => property.Name)]
            : [];

    private static HashSet<string> Parameters(MethodInfo method) =>
        [.. method.GetParameters()
        .Where(parameter => parameter.ParameterType != typeof(CancellationToken))
        .Select(parameter => parameter.Name!)];

    private static string Listed(IEnumerable<string> names) => string.Join(", ", names.Order(StringComparer.Ordinal));

    [Fact]
    public async Task EveryAdvertisedTool_BelongsToExactlyOneToolGroup()
    {
        var advertised = await Advertised();
        var grouped = ToolGroups.All.SelectMany(group => group.Value).ToArray();
        var ungrouped = advertised.Where(tool => ToolGroups.Of(tool) is null).ToArray();

        Assert.NotEmpty(advertised);
        Assert.True(ungrouped.Length is 0, "no tool group holds: " + string.Join(", ", ungrouped));
        Assert.Equal(grouped.Length, grouped.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(advertised.Length, grouped.Length);
    }

    [Fact]
    public async Task TheBudgetProbeSteer_NamesAnAdvertisedToolAndAnAnswerThatReallyCarriesTheNumber()
    {
        var tools = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("call <tool>", ToolCensus.BudgetProbe, StringComparison.Ordinal);
        Assert.Contains("--workspace", ToolCensus.BudgetProbe, StringComparison.Ordinal);
        Assert.Contains("workspace_status prints it", ToolCensus.BudgetProbe, StringComparison.Ordinal);
        Assert.Contains(tools, tool => string.Equals(tool.Name, "workspace_status", StringComparison.Ordinal));

        var status = await server.CallAsync("workspace_status", new() { ["verbose"] = true });

        Assert.Contains("advertised=", status, StringComparison.Ordinal);
        Assert.Contains("toolDescriptions", status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EveryTruncatedAnswer_NamesTheCallThatWidensIt()
    {
        var tools = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var capped = tools
            .Where(tool => Parameters(tool).Contains("maxResults"))
            .Select(tool => tool.Name)
            .ToHashSet(StringComparer.Ordinal);
        var silent = new List<string>();
        var probed = 0;

        foreach (var (tool, arguments, _) in ToolHappyPathE2ETests.Cases.Where(Reads).Where(probe => capped.Contains(probe.Tool)))
        {
            var text = await server.CallAsync(tool, new Dictionary<string, object?>(arguments) { ["maxResults"] = 1 });

            probed++;

            if (Unsteered(text))
                silent.Add(tool + ": " + ToolCensus.FirstLine(text));
        }

        Assert.True(probed >= 10, $"only {probed} capped read tools were probed");
        Assert.True(silent.Count is 0, "a truncated answer ended at a count, naming nothing that widens it: " + string.Join(" | ", silent));
    }

    private static bool Unsteered(string text) =>
        text.Contains("truncated", StringComparison.Ordinal)
        && !text.Contains("narrow with", StringComparison.Ordinal)
        && !text.Contains("next:", StringComparison.Ordinal);

    [Fact]
    public async Task EveryPromotedExample_ReachesTheAdvertisedDescriptionRatherThanOnlyARejectedCall()
    {
        var tools = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var missing = new List<string>();

        foreach (var name in ToolExamples.Promoted)
        {
            var tool = tools.FirstOrDefault(candidate => candidate.Name.Equals(name, StringComparison.Ordinal));

            if (tool is null || !(tool.Description ?? string.Empty).Contains("example: " + ToolExamples.For(name), StringComparison.Ordinal))
                missing.Add(name);
        }

        Assert.True(ToolExamples.Promoted.Count >= 3, "the promoted set went vacuous");
        Assert.True(missing.Count is 0, "promoted but never advertised: " + string.Join(", ", missing));
    }

    private static readonly string[] VerdictShape = ["configuration", "targetFramework", "properties"];

    [Fact]
    public async Task EveryToolWhoseSuccessIsAVerdict_IsDiscoveredFromTheAdvertisedSurface()
    {
        var tools = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var spawning = tools
            .Where(tool => Properties(tool.JsonSchema).IsSupersetOf(VerdictShape))
            .Select(tool => tool.Name)
            .ToArray();
        var covered = ToolCensus.VerdictPrefixed
            .Select(verdict => verdict.Tool)
            .Concat(ToolCensus.ProcessProbes.Select(probe => probe.Tool))
            .ToHashSet(StringComparer.Ordinal);
        var uncensused = spawning.Where(tool => !covered.Contains(tool)).ToArray();

        Assert.True(spawning.Length >= 4, "the verdict-answering family went vacuous: " + string.Join(", ", spawning));
        Assert.True(
            uncensused.Length is 0,
            "advertised as a verdict-answering build or test tool but no verdict census calls it: " + string.Join(", ", uncensused));
        Assert.All(ToolCensus.VerdictPrefixed, verdict => Assert.Contains(verdict.Tool, spawning));
    }

    [Fact]
    public async Task EveryToolThatAdvertisesItReplacesAShellCommand_IsWhereTheGuardRoutesIt()
    {
        var tools = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var advertised = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        foreach (var tool in tools)
        {
            foreach (var command in Shell(tool.Description ?? string.Empty))
            {
                if (!advertised.TryGetValue(command, out var owners))
                    advertised[command] = owners = [with(StringComparer.Ordinal)];

                owners.Add(tool.Name);
            }
        }

        var misrouted = advertised
            .Select(entry => (entry.Key, Routing: ToolGuard.Inspect("Bash", new JsonObject { ["command"] = entry.Key }).Routing ?? string.Empty, Owners: entry.Value))
            .Where(entry => !entry.Owners.Any(owner => entry.Routing.Contains(owner, StringComparison.Ordinal)))
            .Select(entry => $"'{entry.Key}' is advertised by {string.Join("/", entry.Owners)} but the guard routes it to '{entry.Routing}'")
            .ToArray();

        Assert.True(
            advertised.Count >= ToolCensus.MinShellReplacements,
            $"the enrolled shell-command set is a ratchet: {advertised.Count} < {ToolCensus.MinShellReplacements}");

        Assert.True(
            misrouted.Length is 0,
            "the guard sends the agent to a tool other than the one whose description claims the command: " + string.Join("; ", misrouted));
    }

    [Fact]
    public async Task EveryAdvertisedTool_FitsInItsSchemaBudget()
    {
        var surface = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var advertised = surface.Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);
        var over = surface
            .Select(tool => (tool.Name, Tokens: ToolCensus.Tokens(Advertisement(tool))))
            .Where(entry => entry.Tokens > ToolCensus.Schema(entry.Name))
            .OrderByDescending(entry => entry.Tokens)
            .Select(entry => string.Create(CultureInfo.InvariantCulture, $"{entry.Name}={entry.Tokens}"))
            .ToArray();

        Assert.True(surface.Count > 50, "the schema sweep saw too few tools to be a census");
        Assert.True(over.Length is 0, "advertised tools costing more than their schema budget: " + string.Join(", ", over));
        Assert.True(
            ToolCensus.SchemaOverrides.Length <= ToolCensus.MaxSchemaOverrides,
            "the schema budget override set may only shrink");
        Assert.DoesNotContain(ToolCensus.SchemaOverrides, budget => budget.Reason.Length is 0);
        Assert.DoesNotContain(ToolCensus.SchemaOverrides, budget => !advertised.Contains(budget.Tool));
    }

    private static string Advertisement(McpClientTool tool) =>
        tool.Name + (tool.Description ?? string.Empty) + tool.JsonSchema.ToString();

    private static bool NamesArray(JsonElement type) =>
        type.ValueKind is JsonValueKind.String && string.Equals(type.GetString(), "array", StringComparison.Ordinal);

    private static bool IsBatch(JsonElement property) =>
        property.ValueKind is JsonValueKind.Object
        && property.TryGetProperty("type", out var type)
        && DeclaresArray(type);

    private static HashSet<string> BatchParameters(McpClientTool tool)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        if (tool.ProtocolTool.InputSchema.TryGetProperty("properties", out var properties)
            && properties.ValueKind is JsonValueKind.Object)
        {
            foreach (var property in properties.EnumerateObject())
            {
                if (IsBatch(property.Value))
                    names.Add(property.Name);
            }
        }

        return names;
    }

    private static string Pair(string tool, string parameter) => string.Concat(tool, " ", parameter);

    private static (SortedSet<string> Gaps, int Shared) SiblingBatchGaps(IList<McpClientTool> surface)
    {
        var aliased = ParameterAliases.All.Select(alias => Pair(alias.Tool, alias.Alias)).ToHashSet(StringComparer.Ordinal);
        var gaps = new SortedSet<string>(StringComparer.Ordinal);
        var shared = 0;

        foreach (var group in surface.GroupBy(tool => ToolGroups.Of(tool.Name) ?? tool.Name, StringComparer.Ordinal))
        {
            foreach (var parameter in group.SelectMany(BatchParameters).CountBy(name => name, StringComparer.Ordinal).Where(count => count.Value >= 2).Select(count => count.Key))
            {
                shared++;
                gaps.UnionWith(group.Where(tool => !Parameters(tool).Contains(parameter)).Select(tool => Pair(tool.Name, parameter)).Where(gap => !aliased.Contains(gap)));
            }
        }

        return (gaps, shared);
    }

    [Fact]
    public async Task EveryBatchParameterTwoToolsOfAGroupDeclare_IsDeclaredAliasedOrExemptOnEveryOtherToolOfThatGroup()
    {
        var surface = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var (gaps, shared) = SiblingBatchGaps(surface);
        var exempt = ToolCensus.SiblingParameterExempt.Select(entry => Pair(entry.Tool, entry.Parameter)).ToHashSet(StringComparer.Ordinal);
        var unexplained = gaps.Where(gap => !exempt.Contains(gap)).ToArray();
        var stale = exempt.Where(entry => !gaps.Contains(entry)).Order(StringComparer.Ordinal).ToArray();

        Assert.True(shared >= 8, string.Create(CultureInfo.InvariantCulture, $"the census found only {shared} batch parameters shared inside a group"));
        Assert.True(unexplained.Length is 0, "a sibling tool declares it, this tool neither declares nor aliases it, and no exemption says why: " + string.Join(", ", unexplained));
        Assert.True(stale.Length is 0, "exempt but no longer a gap - delete the exemption: " + string.Join(", ", stale));
        Assert.Equal(exempt.Count, ToolCensus.SiblingParameterExempt.Length);
        Assert.All(ToolCensus.SiblingParameterExempt, entry => Assert.True(entry.Reason.Length >= 40, Pair(entry.Tool, entry.Parameter) + " is exempt without a written reason"));
        Assert.True(
            ToolCensus.SiblingParameterExempt.Length <= ToolCensus.MaxSiblingParameterExemptions,
            string.Create(CultureInfo.InvariantCulture, $"the sibling-parameter exemption set is a ratchet: {ToolCensus.SiblingParameterExempt.Length} > {ToolCensus.MaxSiblingParameterExemptions}"));
    }

    [Fact]
    public async Task GetTypeOutline_GivenTheSymbolsSpellingOfItsBatch_OutlinesTheNamedType()
    {
        string[] names = ["OrderService"];

        var answer = await server.CallAsync("get_type_outline", new() { ["symbols"] = names });

        Assert.DoesNotContain("ERROR", answer, StringComparison.Ordinal);
        Assert.Contains("OrderService.Submit", answer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetTypeOutline_GivenTheTypeSpellingOfItsSymbolId_OutlinesTheNamedType()
    {
        var answer = await server.CallAsync("get_type_outline", new() { ["type"] = "OrderService" });

        Assert.DoesNotContain("ERROR", answer, StringComparison.Ordinal);
        Assert.Contains("OrderService.Submit", answer, StringComparison.Ordinal);
    }

    private static bool DeclaresArray(JsonElement type) =>
        NamesArray(type) || (type.ValueKind is JsonValueKind.Array && type.EnumerateArray().Any(NamesArray));
}

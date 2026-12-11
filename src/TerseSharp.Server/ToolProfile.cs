using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace TerseSharp.Server;

public readonly record struct ToolSurface(IReadOnlySet<string>? Advertised, bool MarkupDerived, ToolOverrides? Overrides = null);

public static class ToolProfile
{
    public const string Core = "core";

    public const string All = "all";

    public static readonly IReadOnlySet<string> CoreTools = new HashSet<string>(StringComparer.Ordinal)
    {
        "load_workspace",
        "workspace_status",
        "get_file_outline",
        "get_symbol_source",
        "get_type_outline",
        "search_symbols",
        "find_usages",
        "find_implementations",
        "find_files",
        "search_text",
        "read_text",
        "replace_symbol_body",
        "replace_symbol",
        "add_member",
        "write_text",
        "edit_text",
        "changed_files",
        "diff_symbols",
        "build",
        "run_tests",
        "analyze",
    };

    public static ToolSurface Resolve(string? requested) =>
        Resolve(requested, Environment.GetEnvironmentVariable("TERSE_TOOLS"));

    public static ToolSurface Resolve(string? requested, string? environment)
    {
        var name = requested ?? environment;

        if (string.IsNullOrEmpty(name))
            return new(null, MarkupDerived: true);

        if (string.Equals(name, Core, StringComparison.OrdinalIgnoreCase))
            return new(CoreTools, MarkupDerived: false);

        if (string.Equals(name, All, StringComparison.OrdinalIgnoreCase))
            return new(null, MarkupDerived: false);

        Console.Error.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"terse: --tools '{name}' is not a profile; advertising the families this workspace holds. Use core or all."));

        return new(null, MarkupDerived: true);
    }

    public static bool Advertises(ToolSurface surface, WorkspaceMarkup served, string tool) =>
        surface.Overrides?.Decision(tool)
            ?? ((surface.Advertised?.Contains(tool) ?? true) && served.Serves(tool));

    public static string? Describe(ToolSurface surface, WorkspaceMarkup markup) =>
            surface.Overrides is { Configured: true } overrides
                ? Joined(Narrowed(overrides) + Ignored(overrides), Derived(surface, markup, counted: false)) + Answers
                : Derived(surface, markup, counted: true) is { } derived ? derived + Answers : null;

    public static McpRequestFilter<ListToolsRequestParams, ListToolsResult> Filter(ToolSurface surface, ToolContext context) =>
        next => async (request, cancellationToken) =>
        {
            var listed = await next(request, cancellationToken).ConfigureAwait(false);
            var served = surface.MarkupDerived
                ? await context.ListedAsync(cancellationToken).ConfigureAwait(false)
                : WorkspaceMarkup.Every;

            listed.Tools = [.. listed.Tools.Where(tool => Advertises(surface, served, tool.Name))];

            return listed;
        };

    public static WorkspaceMarkup Served(WorkspaceRegistry registry)
    {
        var leases = registry.LeaseAll();

        try
        {
            if (leases.Length is 0)
                return WorkspaceMarkup.Every;

            var served = default(WorkspaceMarkup);

            foreach (var lease in leases)
                served = served.Union(lease.Workspace.Indexes.MarkupFamilies());

            return served;
        }
        finally
        {
            Released(leases);
        }
    }

    private static string Located(ToolOverrides overrides) => overrides.Path ?? ToolSettings.FileName;

    private static string Joined(string overridden, string? derived) =>
            derived is { Length: > 0 } ? overridden + "; " + derived : overridden;

    private const string Answers = "; every other tool still answers when called by name";

    private static string Narrowed(ToolOverrides overrides) => overrides switch
    {
        { Failure: { } failure } => string.Create(
            CultureInfo.InvariantCulture,
            $"tools={Located(overrides)} could not be read - {failure}; {ToolSettings.Surviving(overrides)}"),
        { Hidden: 0 } => "tools=" + Located(overrides) + " hides nothing",
        _ => string.Create(
            CultureInfo.InvariantCulture,
            $"tools={Located(overrides)} - {overrides.Hidden} hidden ({string.Join(", ", overrides.Off)})"),
    };

    private static string Ignored(ToolOverrides overrides) => overrides.Ignored.IsEmpty
        ? string.Empty
        : "; ignored " + string.Join(", ", overrides.Ignored);

    private static string? Derived(ToolSurface surface, WorkspaceMarkup markup, bool counted)
    {
        if (surface.Advertised is { } advertised)
        {
            return counted
                ? string.Create(CultureInfo.InvariantCulture, $"tools={Core} - {advertised.Count} advertised")
                : "tools=" + Core;
        }

        return surface.MarkupDerived && !markup.Complete
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"tools={markup.Hidden()} hidden - no such file here; each still answers when called by name")
            : null;
    }

    public static async Task<WorkspaceMarkup> ServedAsync(WorkspaceRegistry registry, CancellationToken cancellationToken)
    {
        var leases = registry.LeaseAll();

        try
        {
            if (leases.Length is 0)
                return WorkspaceMarkup.Every;

            var served = default(WorkspaceMarkup);

            foreach (var lease in leases)
                served = served.Union(await ServedByAsync(lease.Workspace, cancellationToken).ConfigureAwait(false));

            return served;
        }
        finally
        {
            Released(leases);
        }
    }

    private static async Task<WorkspaceMarkup> ServedByAsync(LoadedWorkspace workspace, CancellationToken cancellationToken)
    {
        var families = workspace.Indexes.MarkupFamilies();

        if (!families.Razor)
            return families;

        try
        {
            return await RazorGeneratedMap.GeneratorRanAsync(workspace, cancellationToken).ConfigureAwait(false)
                ? families
                : families with { Razor = false };
        }
        catch (ObjectDisposedException)
        {
            return families;
        }
    }

    private static void Released(WorkspaceLease[] leases)
    {
        foreach (var lease in leases)
            lease.Dispose();
    }

    public const string ToolsOptionDescription = "Which tools to advertise: core, a ~20-tool subset, or all, the whole surface. Unset, it advertises the families the loaded solution holds - the default - and an unrecognised value falls back to that. Every other tool still answers when called by name; only the advertised list shrinks, which is the measured lever on tool-selection accuracy. TERSE_TOOLS does the same.";
}

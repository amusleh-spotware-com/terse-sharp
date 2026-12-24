using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace TerseSharp.Server;

internal sealed class CallSession(ServiceProvider provider) : IAsyncDisposable
{
    private readonly ToolContext context = provider.GetRequiredService<ToolContext>();
    private TimeSpan load;
    private bool advertised;

    public IServiceProvider Services => provider;

    public static async Task<CallSession> OpenAsync(CancellationToken cancellationToken)
    {
        var overrides = await ToolSettings.LoadAsync(Directory.GetCurrentDirectory(), cancellationToken).ConfigureAwait(false);
        var services = new ServiceCollection();

        services.AddSingleton(_ => new ToolContext(
            new WorkspaceRegistry(1, watch: false),
            readOnly: false,
            ToolProfile.Resolve(null) with { Overrides = overrides }));

        services.AddToolSingletons();
        services.AddMcpServer().WithToolsFromAssembly();

        return new(services.BuildServiceProvider());
    }

    public async Task LoadAsync(string? workspace, CancellationToken cancellationToken)
    {
        if (workspace is not { Length: > 0 })
            return;

        var started = Stopwatch.GetTimestamp();

        await context.Registry.LoadAsync(workspace, cancellationToken).ConfigureAwait(false);
        load = Stopwatch.GetElapsedTime(started);
    }

    public TimeSpan TakeLoad()
    {
        var taken = load;

        load = TimeSpan.Zero;

        return taken;
    }

    public Tool? Described(string tool) => Tools().FirstOrDefault(served => served.Name == tool);

    public async Task AdvertiseAsync(CancellationToken cancellationToken)
    {
        if (advertised || Tools() is not { Length: > 0 } whole)
            return;

        advertised = true;

        foreach (var tool in whole)
            tool.InputSchema = SchemaCompactor.Compact(tool.InputSchema);

        ToolExamples.Decorate(whole);

        var served = await context.ServedAsync(cancellationToken).ConfigureAwait(false);

        AdvertisedCost.Observe([.. whole.Where(tool => ToolProfile.Advertises(context.Surface, served, tool.Name))], whole);
    }

    public ValueTask DisposeAsync() => provider.DisposeAsync();

    private Tool[] Tools() => [.. provider.GetServices<McpServerTool>().Select(static served => served.ProtocolTool)];
}

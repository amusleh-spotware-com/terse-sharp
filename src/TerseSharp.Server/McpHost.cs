using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using TerseSharp.Server.Dashboard;
using TerseSharp.Server.Reports;

namespace TerseSharp.Server;

public static class McpHost
{
    public static async Task RunAsync(
            string? workspace,
            bool readOnly,
            bool watch,
            WorkspaceAllowance workspaces,
            TimeSpan idleFor,
            string? tools,
            CancellationToken cancellationToken)
    {
        CrashLog.Install(ClientRegistrar.Home());
        OfferMemo.Remember(OfferMode.Once(Environment.GetEnvironmentVariable(OfferMode.Variable)));

        var builder = Host.CreateApplicationBuilder();
        var overrides = await ToolSettings.LoadAsync(Directory.GetCurrentDirectory(), cancellationToken).ConfigureAwait(false);
        var surface = ToolProfile.Resolve(tools) with { Overrides = overrides };
        using var record = new LiveRecord(ClientRegistrar.Home());
        var context = new ToolContext(new WorkspaceRegistry(workspaces.Kept, watch) { IdleFor = idleFor, Spare = workspaces.Spare, LoadedSetChanged = record.Follow }, readOnly, surface);

        var sweep = new FirstRequest(OrphanedBuildHosts.SweepAsync, cancellationToken);

        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Services.AddSingleton(_ => context);
        builder.Services.AddToolSingletons();
        builder.Services
            .AddMcpServer()
            .WithStdioServerTransport()
            .WithToolsFromAssembly()
            .WithRequestFilters(filters =>
            {
                filters.AddCallToolFilter(next => async (request, token) =>
            {
                using var served = context.Registry.Serve();

                return await next(request, token).ConfigureAwait(false);
            });
                if (CallLog.Enabled(Environment.GetEnvironmentVariable(CallLog.Variable)))
                    filters.AddCallToolFilter(CallLog.Filter(ClientRegistrar.Home()));

                filters.AddCallToolFilter(new UsageRecorder(ClientRegistrar.Home(), context.Registry, TimeProvider.System).Filter);

                filters.AddCallToolFilter(SlowCallNote.Filter);
                filters.AddCallToolFilter(record.Announcing);
                filters.AddListToolsFilter(record.Announcing);
                filters.AddCallToolFilter(sweep.Filter);
                filters.AddListToolsFilter(sweep.Filter);
                filters.AddCallToolFilter(ToolArgumentFilter.Structured);
                filters.AddCallToolFilter(next => (request, token) => WorkspaceRouting.RoutedAsync(context.Registry, next, request, token));
                filters.AddCallToolFilter(WriteSerializer.Filter(context.Registry));
                filters.AddCallToolFilter(RepeatSteer.Filter());
                if (AssetBanner.FirstNoticeEnabled(Environment.GetEnvironmentVariable(AssetBanner.Variable)))
                    filters.AddCallToolFilter(AssetBanner.Filter());
                filters.AddListToolsFilter(AdvertisedCost.Filter());
                filters.AddListToolsFilter(ToolExamples.Filter());

                if (surface.Advertised is not null || surface.MarkupDerived || overrides.Configured)
                    filters.AddListToolsFilter(ToolProfile.Filter(surface, context));

                filters.AddListToolsFilter(AdvertisedCost.Unnarrowed());
                filters.AddListToolsFilter(SchemaCompactor.Filter());
            });

        var host = builder.Build();

        context.ToolsChanged = token => Announce(host.Services, token);

        if (ToolSettings.Notice(overrides) is { } notice)
            await Console.Error.WriteLineAsync(notice, cancellationToken).ConfigureAwait(false);

        if (await ClientRegistrar.ProbeAsync(cancellationToken).ConfigureAwait(false) is { } assets)
            AssetBanner.Publish(await ProjectGuard.WithAsync(assets, Directory.GetCurrentDirectory(), cancellationToken).ConfigureAwait(false));

        Preload(host.Services, workspace ?? await WorkspaceSetting.DefaultAsync(Directory.GetCurrentDirectory(), cancellationToken).ConfigureAwait(false), cancellationToken);
        BeginMaintenance(cancellationToken);
        BeginSweep(cancellationToken);
        BeginIdleRelease(host.Services, idleFor, cancellationToken);

        try
        {
            await host.RunAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await record.RetireAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    private static void BeginIdleRelease(IServiceProvider services, TimeSpan idleFor, CancellationToken cancellationToken)
    {
        if (idleFor <= TimeSpan.Zero)
            return;

        var context = services.GetRequiredService<ToolContext>();

        _ = Task.Run(() => ReleaseIdleAsync(context, idleFor, cancellationToken), cancellationToken);
    }

    private static async Task ReleaseIdleAsync(ToolContext context, TimeSpan idleFor, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(Sweep(idleFor));

        while (await Ticked(timer, cancellationToken).ConfigureAwait(false))
        {
            try
            {
                context.Registry.DropIdleCompilations(idleFor);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                await Console.Error.WriteLineAsync("terse idle release failed: " + exception.Message, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private static async Task<bool> Ticked(PeriodicTimer timer, CancellationToken cancellationToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private static TimeSpan Sweep(TimeSpan idleFor) =>
        TimeSpan.FromTicks(Math.Clamp(idleFor.Ticks / 3, TimeSpan.TicksPerMinute, TimeSpan.TicksPerMinute * 5));

    private static void Preload(IServiceProvider services, string? workspace, CancellationToken cancellationToken)
    {
        if (workspace is null)
            return;

        services.GetRequiredService<ToolContext>().BeginPreload(workspace, cancellationToken);
    }

    private static async Task MaintainAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (await ClientRegistrar.RefreshAsync(cancellationToken).ConfigureAwait(false) is { } refreshed)
                await Console.Error.WriteLineAsync(refreshed, cancellationToken).ConfigureAwait(false);

            if (UpdateSettings.Enabled() && UpdateSettings.Requested() is { } request)
                UpdateBanner.Publish(UpdateCheck.Notice(request.Running, await UpdateCheck.RunAsync(request, cancellationToken).ConfigureAwait(false)));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await Console.Error.WriteLineAsync("terse maintenance failed: " + exception.Message, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private static void BeginMaintenance(CancellationToken cancellationToken) =>
        _ = Task.Run(() => MaintainAsync(cancellationToken), cancellationToken);

    private static void BeginSweep(CancellationToken cancellationToken) =>
        _ = Task.Run(ShadowCopyAnalyzerLoader.Sweep, cancellationToken);

    private static Task Announce(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<McpServer>()
            .SendNotificationAsync(NotificationMethods.ToolListChangedNotification, cancellationToken);
}

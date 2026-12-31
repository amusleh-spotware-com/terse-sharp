using TerseSharp.Core;
namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class RegistrationIndexTests
{
    private const string Helper = """
        namespace Fixture.Trading;

        public static class Container
        {
            public static object AddTrading(this object services) => services.AddSingleton<Order>().AddScoped<Order>();
        }
        """;

    private const string Caller = """
        namespace Fixture.Trading;

        public static class Startup
        {
            public static void Configure(object services, object routes)
            {
                services.AddTrading();
                services.AddUnknown();
            }
        }
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OfAsync_ForACallInAFileThatNamesNoLifetimeMethod_ExpandsTheHelperItCalls()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        await WriteAsync(loaded, "Container.cs", Helper);
        await WriteAsync(loaded, "Startup.cs", Caller);
        await loaded.ReloadAsync(Token);

        var index = await RegistrationIndex.OfAsync(loaded.Workspace, Token);
        var added = index.Registrations.Where(static found => found.File.EndsWith("Container.cs", StringComparison.Ordinal) || found.File.EndsWith("Startup.cs", StringComparison.Ordinal)).ToArray();

        Assert.Equal(["AddScoped", "AddSingleton", "AddTrading", "AddTrading"], added.Select(static found => found.Method));
        Assert.Equal(["Container.AddTrading", "Container.AddTrading", "Startup.Configure", "Startup.Configure"], added.Select(static found => found.Container));
        Assert.EndsWith("  via AddTrading()", added[^1].Text, StringComparison.Ordinal);
        Assert.DoesNotContain(index.Registrations, static found => found.Method is "AddUnknown");
    }

    [Fact]
    public async Task OfAsync_AfterTheHelperStopsRegistering_ForgetsItsCalls()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        await WriteAsync(loaded, "Container.cs", Helper);
        await WriteAsync(loaded, "Startup.cs", Caller);
        await loaded.ReloadAsync(Token);
        Assert.Contains((await RegistrationIndex.OfAsync(loaded.Workspace, Token)).Registrations, static found => found.Method is "AddTrading");

        var path = await WriteAsync(loaded, "Container.cs", Helper.Replace("services.AddSingleton<Order>().AddScoped<Order>()", "services", StringComparison.Ordinal));
        await loaded.SyncAsync(path, Token);

        Assert.DoesNotContain((await RegistrationIndex.OfAsync(loaded.Workspace, Token)).Registrations, static found => found.Method is "AddTrading");
    }

    private static async Task<string> WriteAsync(TemporaryWorkspace loaded, string name, string text)
    {
        var path = Path.Combine(loaded.Files.ProjectDirectory, name);

        await File.WriteAllTextAsync(path, text, Token);

        return path;
    }
}

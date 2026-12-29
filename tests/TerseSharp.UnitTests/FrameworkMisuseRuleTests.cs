using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class FrameworkMisuseRuleTests
{
    private const string Usings = "using System; using System.Collections.Concurrent; using System.Collections.Generic; using System.Diagnostics; using System.Linq; using System.Threading; using System.Threading.Tasks; using App; using Microsoft.AspNetCore.Builder; using Microsoft.EntityFrameworkCore; using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.Logging;\n";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.FrameworkMisuse)
    {
        Others =
        [
            """
            namespace Microsoft.Extensions.Logging;
            public interface ILogger { }
            public readonly record struct EventId(int Id);
            public static class LoggerExtensions
            {
                public static void LogError(this ILogger logger, string? message, params object?[] args) { }
                public static void LogError(this ILogger logger, System.Exception? exception, string? message, params object?[] args) { }
                public static void LogWarning(this ILogger logger, string? message, params object?[] args) { }
                public static void LogCritical(this ILogger logger, EventId eventId, string? message, params object?[] args) { }
                public static void LogInformation(this ILogger logger, string? message, params object?[] args) { }
            }
            """,
            """
            namespace Microsoft.Extensions.DependencyInjection;
            public interface IServiceCollection { }
            public sealed class ServiceCollection : IServiceCollection { }
            public sealed class ServiceProvider : System.IServiceProvider { public object? GetService(System.Type serviceType) => null; }
            public static class ServiceCollectionContainerBuilderExtensions { public static ServiceProvider BuildServiceProvider(this IServiceCollection services) => new(); }
            """,
            """
            namespace Microsoft.AspNetCore.Builder;
            public sealed class WebApplicationBuilder { public Microsoft.Extensions.DependencyInjection.IServiceCollection Services { get; } = new Microsoft.Extensions.DependencyInjection.ServiceCollection(); }
            """,
            """
            using System; using System.Collections; using System.Collections.Generic; using System.Linq; using System.Linq.Expressions; using System.Threading; using System.Threading.Tasks;
            namespace Microsoft.EntityFrameworkCore;
            public class DbContext : IDisposable
            {
                public object ChangeTracker => this;
                public int SaveChanges() => 0;
                public Task<int> SaveChangesAsync(CancellationToken token = default) => Task.FromResult(0);
                public void Dispose() { }
            }
            public class DbSet<T> : IQueryable<T>
            {
                public Type ElementType => typeof(T);
                public Expression Expression => throw new NotSupportedException();
                public IQueryProvider Provider => throw new NotSupportedException();
                public void Add(T item) { }
                public IEnumerator<T> GetEnumerator() => throw new NotSupportedException();
                IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
            }
            public static class EntityFrameworkQueryableExtensions { public static Task<List<T>> ToListAsync<T>(this IQueryable<T> source, CancellationToken token = default) => Task.FromResult(new List<T>()); }
            """,
            """
            namespace App;
            public sealed class Order { public int Id { get; set; } public string Name { get; set; } = ""; public System.DateTime Made { get; set; } public bool IsLate => Id > 3; }
            public sealed class Shop : Microsoft.EntityFrameworkCore.DbContext { public Microsoft.EntityFrameworkCore.DbSet<Order> Orders { get; } = new(); public Microsoft.EntityFrameworkCore.DbSet<Order> Returns { get; } = new(); }
            """,
        ],
    };

    [Theory]
    [InlineData("void Run(ILogger logger, Action work) { try { work(); } catch (Exception error) { logger.LogError(\"Failed: {Message}\", error.Message); } }", "logger.LogError reports a failure without its exception", "logger.LogError(error, \"Failed: {Message}\", error.Message)")]
    [InlineData("void Run(ILogger logger, Action work) { try { work(); } catch (Exception error) { logger.LogError(\"{Type}\", error.GetType().Name); } }", "logger.LogError reports a failure without its exception", "logger.LogError(error, \"{Type}\", error.GetType().Name)")]
    [InlineData("void Run(ILogger logger, Action work) { try { work(); } catch (FormatException) { logger.LogWarning(\"Bad\"); } }", "logger.LogWarning reports a failure without its exception", "name the caught exception and call logger.LogWarning(exception, \"Bad\")")]
    [InlineData("void Run(ILogger? logger, Action work) { try { work(); } catch (Exception error) { logger?.LogCritical(new EventId(4), \"Down\"); } }", "logger.LogCritical reports a failure without its exception", "logger.LogCritical(new EventId(4), error, \"Down\")")]
    public void Findings_ForALogThatDropsTheException_PassIt(string member, string measured, string fix) => AssertFinding(member, measured, fix);

    [Theory]
    [InlineData("void Run(ILogger logger, Action work) { try { work(); } catch (Exception error) { logger.LogError(error, \"Failed\"); } }")]
    [InlineData("void Run(ILogger logger, Action work) { try { work(); } catch (Exception) { logger.LogError(\"Failed\"); throw; } }")]
    [InlineData("void Run(ILogger logger, Action work) { try { work(); } catch (Exception error) { logger.LogError(\"Failed\"); throw new InvalidOperationException(\"Failed\", error); } }")]
    [InlineData("void Run(ILogger logger, Action work) { try { work(); } catch (Exception error) { logger.LogError(\"Failed: {Error}\", error.ToString()); } }")]
    [InlineData("void Run(ILogger logger, Action work) { try { work(); } catch (OperationCanceledException) { logger.LogWarning(\"Stopped\"); } }")]
    [InlineData("void Run(ILogger logger, Action work) { try { work(); } catch (Exception error) { logger.LogInformation(\"Skipped: {Message}\", error.Message); } }")]
    [InlineData("void Run(ILogger logger) => logger.LogError(\"Failed\");")]
    [InlineData("sealed class Journal { public void LogError(string text) { } } void Run(Journal logger, Action work) { try { work(); } catch (Exception error) { logger.LogError(error.Message); } }")]
    public void Findings_ForALogThatKeepsTheException_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("void Run(IServiceCollection services) { var provider = services.BuildServiceProvider(); }", "services.BuildServiceProvider() builds a second container with its own singletons", "resolve the service in a factory, which gets the real provider: services.AddSingleton(provider => ...)")]
    [InlineData("void Run(WebApplicationBuilder builder) { var provider = builder.Services.BuildServiceProvider(); }", "builder.Services.BuildServiceProvider() builds a second container with its own singletons", "resolve the service in a factory, which gets the real provider: builder.Services.AddSingleton(provider => ...)")]
    [InlineData("async Task Run(Shop shop) => await Task.WhenAll(shop.Orders.ToListAsync(), shop.Returns.ToListAsync());", "shop runs several calls at once, and a DbContext serves one at a time", "await the calls one after the other, or give each its own context from an IDbContextFactory")]
    [InlineData("async Task Run(Shop shop) { var orders = shop.Orders.ToListAsync(); var returns = shop.Returns.Where(order => order.Id > 1).ToListAsync(); await Task.WhenAll([orders, returns]); }", "shop runs several calls at once, and a DbContext serves one at a time", "await the calls one after the other, or give each its own context from an IDbContextFactory")]
    [InlineData("async Task Run(Shop shop) => await Task.WhenAll(new[] { shop.Orders.ToListAsync(), shop.Returns.ToListAsync() });", "shop runs several calls at once, and a DbContext serves one at a time", "await the calls one after the other, or give each its own context from an IDbContextFactory")]
    [InlineData("void Run(Shop shop, List<Order> orders) { foreach (var order in orders) { shop.Orders.Add(order); shop.SaveChanges(); } }", "shop.SaveChanges() writes to the database once per item of the foreach", "call shop.SaveChanges() once, after the loop")]
    [InlineData("async Task Run(Shop shop, List<Order> orders) { foreach (var order in orders) { order.Id++; await shop.SaveChangesAsync(); } }", "shop.SaveChangesAsync() writes to the database once per item of the foreach", "call shop.SaveChangesAsync() once, after the loop")]
    [InlineData("IEnumerable<Order> Run(Shop shop) => shop.Orders.ToList().Where(order => order.Id > 3);", "ToList loads every row before Where picks some", "shop.Orders.Where(order => order.Id > 3).ToList()")]
    [InlineData("async Task<IEnumerable<Order>> Run(Shop shop, CancellationToken token) => (await shop.Orders.ToListAsync(token).ConfigureAwait(false)).Where(order => order.Name.StartsWith(\"a\"));", "ToListAsync loads every row before Where picks some", "await shop.Orders.Where(order => order.Name.StartsWith(\"a\")).ToListAsync(token)")]
    public void Findings_ForACallTheFrameworkPunishesLater_SayHow(string member, string measured, string fix) => AssertFinding(member, measured, fix);

    [Theory]
    [InlineData("void Run() { var provider = new ServiceCollection().BuildServiceProvider(); }")]
    [InlineData("void Run() { IServiceCollection services = new ServiceCollection(); var provider = services.BuildServiceProvider(); }")]
    [InlineData("IServiceProvider Run(IServiceCollection services) => services.BuildServiceProvider();")]
    [InlineData("sealed record Host(IServiceProvider Services); Host Run(IServiceCollection services) => new Host(services.BuildServiceProvider());")]
    [InlineData("sealed class Tool { public IServiceCollection Services { get; } = new ServiceCollection(); } void Run(Tool tool) { var provider = tool.Services.BuildServiceProvider(); }")]
    [InlineData("async Task Run(Shop shop, Shop other) => await Task.WhenAll(shop.Orders.ToListAsync(), other.Returns.ToListAsync());")]
    [InlineData("Shop Open() => new(); async Task Run() => await Task.WhenAll(Open().Orders.ToListAsync(), Open().Orders.ToListAsync());")]
    [InlineData("async Task Run(Shop shop) { await shop.Orders.ToListAsync(); await shop.Returns.ToListAsync(); }")]
    [InlineData("async Task Run(Shop shop) => await Task.WhenAll(shop.Orders.ToListAsync(), Task.Delay(4));")]
    [InlineData("void Run(Shop shop, List<Order> orders) { foreach (var order in orders) shop.Orders.Add(order); shop.SaveChanges(); }")]
    [InlineData("async Task Run(Shop shop, List<Order> orders, Queue<int> made) { foreach (var order in orders) { shop.Orders.Add(order); await shop.SaveChangesAsync(); made.Enqueue(order.Id); } }")]
    [InlineData("void Run(Shop shop, List<Order> orders) { foreach (var batch in orders.Chunk(100)) { shop.Orders.Add(batch[0]); shop.SaveChanges(); } }")]
    [InlineData("void Run(Shop shop, List<Order> orders) { var count = 0; foreach (var order in orders) { shop.Orders.Add(order); if (++count % 100 == 0) shop.SaveChanges(); } }")]
    [InlineData("void Run(Shop shop, List<List<Order>> batches) { foreach (var batch in batches) { foreach (var order in batch) shop.Orders.Add(order); shop.SaveChanges(); } }")]
    [InlineData("void Run(List<Order> orders) { foreach (var order in orders) { using var shop = new Shop(); shop.Orders.Add(order); shop.SaveChanges(); } }")]
    [InlineData("void Run(Shop shop, List<Order> orders) { foreach (var order in orders) { try { shop.SaveChanges(); } catch (InvalidOperationException) { order.Id = 0; } } }")]
    [InlineData("void Run(Shop shop) { while (true) { shop.SaveChanges(); } }")]
    [InlineData("async Task Run(Shop shop, IAsyncEnumerable<Order> orders) { await foreach (var order in orders) { shop.Orders.Add(order); shop.SaveChanges(); } }")]
    [InlineData("void Run(Shop shop, BlockingCollection<Order> orders) { foreach (var order in orders.GetConsumingEnumerable()) { shop.Orders.Add(order); shop.SaveChanges(); } }")]
    [InlineData("sealed class Notes { public void SaveChanges() { } } void Run(Notes notes, List<int> all) { foreach (var item in all) notes.SaveChanges(); }")]
    [InlineData("IEnumerable<Order> Run(Shop shop) => shop.Orders.AsEnumerable().Where(order => order.Id > 3);")]
    [InlineData("static bool Fits(Order order) => order.Id > 3; IEnumerable<Order> Run(Shop shop) => shop.Orders.ToList().Where(order => Fits(order));")]
    [InlineData("IEnumerable<Order> Run(Shop shop) => shop.Orders.ToList().Where(order => order.IsLate);")]
    [InlineData("IEnumerable<Order> Run(Shop shop) => shop.Orders.ToList().Where(order => order.Made.Kind == DateTimeKind.Utc);")]
    [InlineData("IEnumerable<Order> Run(Shop shop) => shop.Orders.ToList().Where(order => order is { Id: > 3 });")]
    [InlineData("IEnumerable<Order> Run(Shop shop) => shop.Orders.ToList().Where((order, at) => at > 3);")]
    [InlineData("IEnumerable<Order> Run(List<Order> orders) => orders.ToList().Where(order => order.Id > 3);")]
    public void Findings_ForACallTheFrameworkExpects_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("string Run(Process process) { process.WaitForExit(); return process.StandardOutput.ReadToEnd(); }", "process.WaitForExit waits before process.StandardOutput is read, so a full pipe stops both", "read process.StandardOutput before the wait; with both streams redirected, start ReadToEndAsync on each first")]
    [InlineData("string Run(Process process) { var text = process.StandardOutput.ReadToEnd(); if (!process.WaitForExit(500)) return text; return process.StandardError.ReadToEnd(); }", "process.WaitForExit waits before process.StandardError is read, so a full pipe stops both", "read process.StandardError before the wait; with both streams redirected, start ReadToEndAsync on each first")]
    [InlineData("async Task<string> Run(Process process) { await process.WaitForExitAsync(); return await process.StandardOutput.ReadToEndAsync(); }", "process.WaitForExitAsync waits before process.StandardOutput is read, so a full pipe stops both", "read process.StandardOutput before the wait; with both streams redirected, start ReadToEndAsync on each first")]
    public void Findings_ForAWaitBeforeTheRead_NameTheStream(string member, string measured, string fix) => AssertFinding(member, measured, fix);

    [Theory]
    [InlineData("string Run(Process process) { var text = process.StandardOutput.ReadToEnd(); process.WaitForExit(); return text; }")]
    [InlineData("async Task<string> Run(Process process) { var text = process.StandardOutput.ReadToEndAsync(); process.WaitForExit(); Console.WriteLine(process.StandardOutput.EndOfStream); return await text; }")]
    [InlineData("string Run(Process process) { process.Kill(); process.WaitForExit(); return process.StandardOutput.ReadToEnd(); }")]
    [InlineData("string Run(Process process, bool quiet) { if (quiet) { process.WaitForExit(); return \"\"; } return process.StandardOutput.ReadToEnd(); }")]
    [InlineData("string Run(Process process, Process other) { process.WaitForExit(); return other.StandardOutput.ReadToEnd(); }")]
    [InlineData("void Run(Process process) => process.WaitForExit();")]
    public void Findings_ForAReadThatIsUnderWay_AreNone(string member) => AssertSilent(member);

    private static void AssertFinding(string member, string measured, string fix)
    {
        var source = Sample(member);

        Assert.Empty(Probe.Errors(source));

        var finding = Assert.Single(Probe.Findings(source));

        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    private static void AssertSilent(string member)
    {
        var source = Sample(member);

        Assert.Empty(Probe.Errors(source));
        Assert.Empty(Probe.Measured(source));
    }

    private static string Sample(string member) => Usings + "public sealed class Sample { " + member + " }\n";
}

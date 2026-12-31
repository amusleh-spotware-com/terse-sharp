using System.Collections.Frozen;
using TerseSharp.Dashboard.Contracts;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

public sealed class MemoryReportsTests
{
    private static readonly string Repositories = Path.Combine(Path.GetTempPath(), "terse-memory");
    private static readonly string Shop = Path.Combine(Repositories, "shop");
    private static readonly string Ledger = Path.Combine(Repositories, "ledger");
    private static readonly string Tools = Path.Combine(Repositories, "tools");

    [Fact]
    public void Report_SplitsAServerByItsLoadedFiles_AndSaysWhichSharesAreEstimates()
    {
        var report = MemoryReports.Report(
            [
                new(1_000, [new(Shop, 300), new(Ledger, 100)]),
                new(500, [new(Shop, 10)]),
                new(900, [new(Tools, 1)]),
                new(2_000, []),
            ],
            FrozenSet.Create(StringComparer.Ordinal, RepositoryIdentity.Key(Shop)));

        Assert.Equal((4_400L, 4), (report.Bytes, report.Servers));
        Assert.Equal(
            [
                new("shop", new(1_250, 2, Estimated: true)) { Key = RepositoryIdentity.Key(Shop) },
                new("tools", new(900, 1, Estimated: false)),
                new("ledger", new(250, 1, Estimated: true)),
                new MemoryRow("No repository", new(2_000, 1, Estimated: false)),
            ],
            report.Rows);
        Assert.Equal(1_250, report.ShareOf(RepositoryIdentity.Key(Shop))?.Bytes);
        Assert.Null(report.ShareOf(RepositoryIdentity.Key(Ledger)));
    }

    [Fact]
    public void Report_ForSeveralSolutionsOfOneRepository_EstimatesNothing()
    {
        var row = Assert.Single(MemoryReports.Report([new(1_001, [new(Shop, 7), new(Shop, 3)])], []).Rows);

        Assert.Equal(new(1_001, 1, Estimated: false), row.Share);
    }

    [Fact]
    public void Report_ForAnySplit_AddsUpToTheTotalToTheByte()
    {
        var random = new Random(20260101);

        for (var round = 0; round < 500; round++)
        {
            HeldServer[] servers = [.. Enumerable.Range(0, random.Next(0, 6)).Select(_ => Server(random))];
            var report = MemoryReports.Report(servers, []);

            Assert.Equal(servers.Sum(static server => server.Bytes), report.Bytes);
            Assert.Equal(report.Bytes, report.Rows.Sum(static row => row.Share.Bytes));
            Assert.All(report.Rows, static row => Assert.True(row.Share.Bytes >= 0));
        }
    }

    private static HeldServer Server(Random random) => new(
        random.NextInt64(1, 64L << 30),
        [.. new[] { Shop, Ledger, Tools }.Where(_ => random.Next(2) is 0).Select(path => new HeldRepository(path, random.Next(1, 60_000)))]);
}

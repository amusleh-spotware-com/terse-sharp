namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class DiffSymbolsNamesE2ETests(TerseServerFixture server)
{
    private const string Reconciler = "src/Fixture.Trading/Reconciler.cs";
    private const string Awkward = "src/Fixture.Trading/Awkward.cs";
    private const string Marker = "  EXACT ";

    [Fact]
    public async Task DiffSymbols_PrintsShortNames_ThatResolveToTheSameDeclarationAsTheirDocumentationIds()
    {
        await TouchedAsync([Reconciler, Awkward], async () =>
        {
            var names = Named(await DiffAsync("short"));
            var ids = Named(await DiffAsync("full"));

            Assert.Contains("Reconciler.Reconcile(Order, decimal)", names);
            Assert.Contains("Awkward.Ordinary", names);
            Assert.Contains("P:Fixture.Trading.Awkward.Item(System.Int32)", names);
            Assert.Contains(names, static name => name.StartsWith("M:Fixture.Trading.Awkward.Echo``1", StringComparison.Ordinal));
            Assert.Contains(names, static name => name.StartsWith("M:Fixture.Trading.Boxed`1.Unwrap", StringComparison.Ordinal));
            Assert.All(ids, static id => Assert.Equal(':', id[1]));
            Assert.Equal(ids.Length, names.Length);

            foreach (var (name, id) in names.Zip(ids))
                Assert.Contains(id, await server.CallAsync("get_symbol", new() { ["symbolId"] = name }), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task DiffSymbols_ForANameAnotherNamespaceAlsoDeclares_KeepsTheDocumentationId()
    {
        const string Twin = "src/Fixture.Trading/TwinReconcilerProbe.cs";

        await server.CallAsync("write_text", new() { ["path"] = Twin, ["content"] = "namespace Fixture.Other;\n\npublic sealed class Reconciler\n{\n    public int Reconcile(Fixture.Trading.Order order) => order is null ? 0 : 1;\n}\n" });

        try
        {
            await TouchedAsync([Reconciler], async () =>
            {
                var names = Named(await DiffAsync("short"));

                Assert.Contains("M:Fixture.Trading.Reconciler.Reconcile(Fixture.Trading.Order)~System.Int32", names);
                Assert.Contains("Reconciler.Reconcile(Order, decimal)", names);
            });
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Twin, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task DiffSymbols_WithAnUnknownIdsValue_IsRefusedNamingBothValues()
    {
        var text = await DiffAsync("fulll");

        Assert.StartsWith("ERROR InvalidArgument: ids='fulll' is not a known value", text, StringComparison.Ordinal);
        Assert.Contains("remedy: pass ids=short", text, StringComparison.Ordinal);
    }

    private Task<string> DiffAsync(string ids) =>
        server.CallAsync("diff_symbols", new() { ["paths"] = new[] { Reconciler, Awkward }, ["ids"] = ids });

    private static string[] Named(string answer) =>
    [
        .. answer.Split('\n')
            .Where(static line => line.Contains(Marker, StringComparison.Ordinal))
            .Select(static line => line[(line.IndexOf(Marker, StringComparison.Ordinal) + Marker.Length)..].Trim()),
    ];

    private static async Task TouchedAsync(IReadOnlyList<string> paths, Func<Task> assert)
    {
        var originals = new List<(string Full, string Text, DateTime Written)>(paths.Count);

        try
        {
            foreach (var full in paths.Select(static path => Path.Combine(TerseServerFixture.FixtureRoot, path)))
            {
                var text = await File.ReadAllTextAsync(full, TestContext.Current.CancellationToken);

                originals.Add((full, text, File.GetLastWriteTimeUtc(full)));
                await File.WriteAllTextAsync(full, text.Replace("    public ", "    public  ", StringComparison.Ordinal), TestContext.Current.CancellationToken);
            }

            await assert();
        }
        finally
        {
            foreach (var (full, text, written) in originals)
                await FixtureFile.RestoreAsync(full, text, written);
        }
    }
}

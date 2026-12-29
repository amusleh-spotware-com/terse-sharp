using System.Text;

namespace TerseSharp.E2ETests;

public sealed class FileEncodingE2ETests
{
    private const string Plain = "namespace Fixture.Trading;\n\n// cafe\npublic sealed class Cafe\n{\n    public int Price() => 1;\n}\n";

    private static readonly string Accented = Plain.Replace("cafe", "caf\u00e9", StringComparison.Ordinal);

    [Fact]
    public async Task EditTools_OnAFileThatIsNotUtf8_KeepItsBytesAndRefuseACharacterItCannotStore()
    {
        await using var solution = await StartAsync("src/Fixture.Trading/Cafe.cs", Encoding.Latin1.GetBytes(Accented));
        var path = Path.Combine(solution.ProjectDirectory, "Cafe.cs");

        await EditedAsync(solution, path, "=> 1;", "=> 2;");
        Assert.Equal(Priced("2"), await BytesAsync(path));

        await ReplacedAsync(solution, "public int Price() => 3;");
        Assert.Equal(Priced("3"), await BytesAsync(path));

        var refused = await ReplacedAsync(solution, "public string Price() => \"\u2192\";");

        Assert.StartsWith("ERROR InvalidArgument: 'src", refused, StringComparison.Ordinal);
        Assert.Contains("holds a character that encoding cannot store, so nothing was written", refused, StringComparison.Ordinal);
        Assert.Equal(Priced("3"), await BytesAsync(path));
    }

    [Fact]
    public async Task ALookup_AfterAnExternalSaveThatIsNotUtf8_LeavesTheFileAsItWasSaved()
    {
        await using var solution = await StartAsync("src/Fixture.Trading/Cafe.cs", Encoding.ASCII.GetBytes(Plain));
        var path = Path.Combine(solution.ProjectDirectory, "Cafe.cs");

        await solution.CallAsync("find_usages", new() { ["symbolId"] = "Cafe.Price" });
        await File.WriteAllBytesAsync(path, Priced("1"), TestContext.Current.CancellationToken);
        var saved = File.GetLastWriteTimeUtc(path);
        await solution.CallAsync("get_file_outline", new() { ["path"] = path });

        Assert.Equal(Priced("1"), await BytesAsync(path));
        Assert.Equal(saved, File.GetLastWriteTimeUtc(path));

        await ReplacedAsync(solution, "public int Price() => 2;");
        Assert.Equal(Priced("2"), await BytesAsync(path));
    }

    [Fact]
    public async Task EditText_OnATextFileThatIsNotUtf8_KeepsItsBytesAndRefusesACharacterItCannotStore()
    {
        await using var solution = await StartAsync("notes.md", Encoding.Latin1.GetBytes("# Notes\n\ncaf\u00e9 one\n"));
        var path = Path.Combine(solution.Root, "notes.md");

        Assert.Contains("caf\u00e9 one", await solution.CallAsync("read_text", new() { ["path"] = path }), StringComparison.Ordinal);

        await EditedAsync(solution, path, "one", "two");
        Assert.Equal(Encoding.Latin1.GetBytes("# Notes\n\ncaf\u00e9 two\n"), await BytesAsync(path));

        var refused = await EditedAsync(solution, path, "two", "\u2192");

        Assert.StartsWith("ERROR InvalidArgument: ", refused, StringComparison.Ordinal);
        Assert.Contains("save the file as UTF-8 first", refused, StringComparison.Ordinal);
        Assert.Equal(Encoding.Latin1.GetBytes("# Notes\n\ncaf\u00e9 two\n"), await BytesAsync(path));
    }

    private static Task<string> EditedAsync(TerseTempSolution solution, string path, string oldText, string newText) =>
        solution.CallAsync("edit_text", new() { ["path"] = path, ["oldText"] = oldText, ["newText"] = newText });

    private static Task<string> ReplacedAsync(TerseTempSolution solution, string declaration) =>
        solution.CallAsync("replace_symbol", new() { ["symbolId"] = "Cafe.Price", ["declaration"] = declaration });

    private static byte[] Priced(string price) =>
        Encoding.Latin1.GetBytes(Accented.Replace("=> 1;", "=> " + price + ";", StringComparison.Ordinal));

    private static Task<byte[]> BytesAsync(string path) => File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);

    private static Task<TerseTempSolution> StartAsync(string relative, byte[] bytes) => TerseTempSolution.StartAsync(
        watch: false,
        TestContext.Current.CancellationToken,
        root => File.WriteAllBytesAsync(Path.Combine(root, relative), bytes, TestContext.Current.CancellationToken));
}

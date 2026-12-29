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

    [Theory]
    [InlineData("xaml_set_property", "Views/Cafe.xaml", "Width=\"1\"", "Width=\"2\"", "target=#Host", "property=Width", "value=2")]
    [InlineData("resx_set", "Cafe.resx", "<value>one</value>", "<value>two</value>", "key=Name", "value=two")]
    [InlineData("project_set_property", "Fixture.Trading.csproj", "<Deterministic>true</Deterministic>", "<Deterministic>false</Deterministic>", "name=Deterministic", "value=false")]
    public async Task MarkupResourceAndProjectWriters_OnAFileThatIsNotUtf8_KeepItsBytes(string tool, string file, string before, string after, params string[] arguments)
    {
        var relative = "src/Fixture.Trading/" + file;
        await using var solution = await StartAsync(relative, Encoding.Latin1.GetBytes(Document(file, before)));
        var call = arguments.Select(static argument => argument.Split('=', 2)).ToDictionary(static pair => pair[0], static pair => (object?)pair[1], StringComparer.Ordinal);
        call[tool is "project_set_property" ? "project" : "path"] = relative;

        var answer = await solution.CallAsync(tool, call);

        Assert.DoesNotContain("ERROR", answer, StringComparison.Ordinal);
        Assert.Equal(Document(file, after), Encoding.Latin1.GetString(await BytesAsync(Path.Combine(solution.Root, relative))));
    }

    [Fact]
    public async Task ResxSet_OfTwoFilesWhereTheSecondCannotStoreItsText_NamesEachOutcomeAndLeavesTheRefusedFileAlone()
    {
        await using var solution = await StartAsync("src/Fixture.Trading/Cafe.resx", Encoding.Latin1.GetBytes(Document("Cafe.resx", "<value>one</value>")));
        var first = Path.Combine(solution.ProjectDirectory, "Strings.resx");
        var second = Path.Combine(solution.ProjectDirectory, "Cafe.resx");
        var before = await BytesAsync(second);

        var answer = await solution.CallAsync("resx_set", new()
        {
            ["files"] = new object[]
            {
                new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = "src/Fixture.Trading/Strings.resx", ["entries"] = "Fresh_Key=Fresh" },
                new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = "src/Fixture.Trading/Cafe.resx", ["entries"] = "Name=\u2192" },
            },
        });

        Assert.Contains("Strings.resx  changedLines=", answer, StringComparison.Ordinal);
        Assert.Contains("REFUSED files[1] src/Fixture.Trading/Cafe.resx: InvalidArgument", answer, StringComparison.Ordinal);
        Assert.Contains("Fresh_Key", await File.ReadAllTextAsync(first, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(before, await BytesAsync(second));
    }

    [Fact]
    public async Task RenameSymbol_WithMarkupThatIsNotUtf8_RewritesBothHalvesOrNeither()
    {
        const string Code = "namespace Fixture.Trading;\n\npublic sealed partial class CafeView\n{\n    private void Press(object sender, System.EventArgs arguments) { }\n}\n";
        const string Markup = "<?xml version=\"1.0\" encoding=\"iso-8859-1\"?>\n<Window x:Class=\"Fixture.Trading.CafeView\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">\n    <Button Content=\"caf\u00e9\" Click=\"Press\" />\n</Window>\n";
        await using var solution = await TerseTempSolution.StartAsync(watch: false, TestContext.Current.CancellationToken, async root =>
        {
            await File.WriteAllTextAsync(Path.Combine(root, "src/Fixture.Trading/Views/CafeView.xaml.cs"), Code, TestContext.Current.CancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(root, "src/Fixture.Trading/Views/CafeView.xaml"), Encoding.Latin1.GetBytes(Markup), TestContext.Current.CancellationToken);
        });
        var view = Path.Combine(solution.ProjectDirectory, "Views", "CafeView.xaml");

        var refused = await solution.CallAsync("rename_symbol", new() { ["symbolId"] = "CafeView.Press", ["newName"] = "\u041d\u0430\u0436\u0430\u0442\u044c" });
        Assert.Contains("holds a character that encoding cannot store, so nothing was written", refused, StringComparison.Ordinal);
        Assert.Equal(Code, await File.ReadAllTextAsync(view + ".cs", TestContext.Current.CancellationToken));

        await solution.CallAsync("rename_symbol", new() { ["symbolId"] = "CafeView.Press", ["newName"] = "Pressed" });
        Assert.Contains("void Pressed(", await File.ReadAllTextAsync(view + ".cs", TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(Encoding.Latin1.GetBytes(Markup.Replace("\"Press\"", "\"Pressed\"", StringComparison.Ordinal)), await BytesAsync(view));
    }

    private static string Document(string file, string line) => Path.GetExtension(file) switch
    {
        ".xaml" => "<?xml version=\"1.0\" encoding=\"iso-8859-1\"?>\n<Grid x:Name=\"Host\" Tag=\"caf\u00e9\" " + line + " xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" />\n",
        ".resx" => "<?xml version=\"1.0\" encoding=\"iso-8859-1\"?>\n<root>\n  <data name=\"Name\" xml:space=\"preserve\">\n    " + line + "\n    <comment>caf\u00e9</comment>\n  </data>\n</root>\n",
        _ => "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <!-- caf\u00e9 -->\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n    <Nullable>enable</Nullable>\n    <ImplicitUsings>enable</ImplicitUsings>\n    " + line + "\n  </PropertyGroup>\n</Project>\n",
    };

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

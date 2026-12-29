using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class NewFileEndingTests : IDisposable
{
    private readonly DirectoryInfo sandbox = Directory.CreateTempSubdirectory("terse-new-ending-");

    public void Dispose() => sandbox.Delete(recursive: true);

    [Theory]
    [InlineData("a\nb\n", "\n")]
    [InlineData("a\r\nb\r\n", "\r\n")]
    public async Task ChooseAsync_OutsideEveryWorkspace_KeepsTheEndingOfTheContent(string content, string expected) =>
        Assert.Equal(new ChosenEnding(expected, Own: true), await ChooseAsync("notes.txt", content, null));

    [Theory]
    [InlineData("a\nb\n", "\r\n", "\n")]
    [InlineData("a\r\nb\r\n", "\n", "\r\n")]
    public async Task ChooseAsync_ForAShellScriptNoEditorConfigGoverns_KeepsTheEndingOfTheContent(string content, string workspace, string expected)
    {
        await ConfigureAsync("root = true\n\n[*.cs]\nend_of_line = crlf\n");

        Assert.Equal(new ChosenEnding(expected, Own: true), await ChooseAsync("run.sh", content, workspace));
    }

    [Theory]
    [InlineData("lf", "\n")]
    [InlineData("crlf", "\r\n")]
    public async Task ChooseAsync_ForAShellScriptEditorConfigGoverns_TakesItsEndOfLine(string declared, string expected)
    {
        await ConfigureAsync("root = true\n\n[*]\nend_of_line = " + declared + "\n");

        Assert.Equal(new ChosenEnding(expected, Own: false), await ChooseAsync("run.sh", "a\nb\r\nc\n", "\n"));
    }

    [Fact]
    public async Task ChooseAsync_ForAnyOtherFileInTheWorkspace_TakesTheWorkspacesEnding() =>
        Assert.Equal(new ChosenEnding("\r\n", Own: false), await ChooseAsync("notes.md", "a\nb\n", "\r\n"));

    private Task<ChosenEnding> ChooseAsync(string name, string content, string? workspace) =>
        NewFileEnding.ChooseAsync(Path.Combine(sandbox.FullName, name), content, workspace, TestContext.Current.CancellationToken);

    private Task ConfigureAsync(string text) =>
        File.WriteAllTextAsync(Path.Combine(sandbox.FullName, ".editorconfig"), text, TestContext.Current.CancellationToken);
}

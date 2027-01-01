using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class HeldPlanWriteTests
{
    [Theory]
    [InlineData("planned on\n", "new\n", null)]
    [InlineData("saved by another program\n", "saved by another program\n", "plan.md changed after this call read it")]
    public async Task WriteTextManyAsync_ForAFileSavedAfterItWasPlanned_KeepsTheSavedText(string onDisk, string expected, string? refusal)
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var path = Path.Combine(loaded.Workspace.Root, "plan.md");

        await File.WriteAllTextAsync(path, onDisk, TestContext.Current.CancellationToken);

        var written = await FileService.WriteTextManyAsync(loaded.Workspace, [new("plan.md", "new\n", Base: "planned on\n")], dryRun: false, force: false, allowErrors: false, verbose: false, allowPolicy: false, overwrite: true, TestContext.Current.CancellationToken);

        Assert.Equal(refusal is null, written.IsOk);
        Assert.Contains(refusal ?? string.Empty, written.Error?.Message ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal(expected, (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Replace("\r\n", "\n", StringComparison.Ordinal));
    }
}

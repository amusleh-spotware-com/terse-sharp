using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class RazorEditGateTests
{
    private const string Edited = "<p>edited</p>\n";

    private static readonly RazorEditOptions Options = new("razor_set_attribute", DryRun: false, AllowErrors: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ApplyAsync_WhenThePageWasSavedOutsideAfterTheRead_RefusesAndKeepsTheSave()
    {
        using var project = await RazorProject.OpenAsync(Token);
        var context = Assert.IsType<RazorContext>((await RazorOpen.AtAsync(project.Workspace, project.Page, Token)).Value);

        await File.WriteAllTextAsync(project.Page, RazorProject.Outside, Token);

        var refused = await RazorEditGate.ApplyAsync(context, Edited, Options, Token);

        Assert.False(refused.IsOk);
        Assert.Equal(TerseErrorCode.EditConflict, refused.Error?.Code);
        Assert.Equal(RazorProject.Outside, await File.ReadAllTextAsync(project.Page, Token));
    }

    [Fact]
    public async Task ApplyAsync_ForALandedEdit_NeverLetsRoslynWriteThePageASecondTime()
    {
        using var project = await RazorProject.OpenAsync(Token);
        var context = Assert.IsType<RazorContext>((await RazorOpen.AtAsync(project.Workspace, project.Page, Token)).Value);
        var attempts = 0;

        project.Workspace.BeforeAttempt = () => attempts++;

        var landed = await RazorEditGate.ApplyAsync(context, Edited, Options, Token);

        Assert.True(landed.IsOk);
        Assert.Equal(0, attempts);
        Assert.DoesNotContain("workspace=stale", landed.Value, StringComparison.Ordinal);
        Assert.Equal(Edited, await File.ReadAllTextAsync(project.Page, Token));
        Assert.Equal(Edited, (await project.HeldAsync(project.Page, Token)).ToString());
    }
}

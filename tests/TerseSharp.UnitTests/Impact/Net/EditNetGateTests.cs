using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests.Impact.Net;

public sealed class EditNetGateTests
{
    [Fact]
    public async Task EveryShape_ThroughTheGateItself_LandsOnlyWhereAFullCompileFindsNoNewError()
    {
        using var disk = await NetDisk.OpenAsync(TestContext.Current.CancellationToken);
        List<string> mismatches = [];
        var (kept, refused) = (0, 0);

        Assert.Empty((await TruthAsync(disk)).Errors);

        foreach (var shape in NetShape.All.Where(shape => shape is { Old.Length: > 0, New.Length: > 0 } && File.Exists(disk.PathOf(shape.Path))))
        {
            var landed = await AppliedAsync(disk, shape, allowErrors: false);
            var broken = landed ? await IsBrokenAsync(disk) : await IsBrokenAfterAsync(disk, shape);

            kept += landed ? 1 : 0;
            refused += landed ? 0 : 1;

            if (landed == broken)
                mismatches.Add(shape.Name + (landed ? " landed and breaks the build" : " was refused and breaks nothing"));

            if (landed)
                await disk.Workspace.UndoAsync(TestContext.Current.CancellationToken);

            if (await IsBrokenAsync(disk))
                mismatches.Add(shape.Name + " is still there after the undo");
        }

        Assert.True(mismatches.Count is 0, string.Join('\n', mismatches));
        Assert.InRange(kept, 8, int.MaxValue);
        Assert.InRange(refused, 50, int.MaxValue);
    }

    private static async Task<bool> IsBrokenAfterAsync(NetDisk disk, NetShape shape)
    {
        await AppliedAsync(disk, shape, allowErrors: true);

        var broken = await IsBrokenAsync(disk);

        await disk.Workspace.UndoAsync(TestContext.Current.CancellationToken);

        return broken;
    }

    private static async Task<bool> AppliedAsync(NetDisk disk, NetShape shape, bool allowErrors)
    {
        var solution = disk.Workspace.Solution;
        var edited = await NetTexts.ChangedAsync(solution, shape, disk.PathOf(shape.Path)) ?? throw new InvalidOperationException(shape.Name + " does not fit its file");
        DocumentId[] changed = [.. solution.GetDocumentIdsWithFilePath(disk.PathOf(shape.Path))];
        var result = await EditGate.ApplyAsync(disk.Workspace, edited, changed, new EditOptions("edit_text", DryRun: false, allowErrors), TestContext.Current.CancellationToken);

        return result.IsOk;
    }

    private static async Task<bool> IsBrokenAsync(NetDisk disk) => (await TruthAsync(disk)).Errors.Count > 0;

    private static Task<EditGate.Tally> TruthAsync(NetDisk disk) => NetTruth.OfAsync(disk.Workspace.Solution.Projects, TestContext.Current.CancellationToken);
}

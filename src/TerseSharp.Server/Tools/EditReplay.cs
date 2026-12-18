namespace TerseSharp.Server.Tools;

internal static class EditReplay
{
    internal static async Task<string> ReplayedAsync(string root, FileService.TextEdit[] held, Func<FileService.TextEdit[], Task<string>> edited, CancellationToken cancellationToken)
    {
        var split = await ReplayedEdits.SplitAsync(root, held, cancellationToken).ConfigureAwait(false);

        return split switch
        {
            { Applied: [] } => await edited(held).ConfigureAwait(false),
            { Pending: [] } => "0 files changed - every held edit already landed\n" + string.Join('\n', split.Applied),
            _ => TrailingToken.Appended(await edited(split.Pending).ConfigureAwait(false), string.Join('\n', split.Applied)),
        };
    }
}

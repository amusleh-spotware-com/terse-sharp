namespace TerseSharp.Server.Tools;

public sealed partial class FileTools
{
    private readonly record struct FileCorrection(string Token, FileService.FileWrite[] Files, string[]? Usings, bool AllowEmpty);

    private Task<string> Corrected(TerseError? refusal, string? workspace, FileCorrection correction, WriteOptions options, CancellationToken cancellationToken)
    {
        if (refusal is not null)
            return Task.FromResult(refusal.Render());

        if (EditTools.Held(correction.Token, "write_text") is not { } held)
            return Task.FromResult(HeldTokens.AreSeveral(correction.Token) ? Unsplit().Render() : EditTools.Unknown(correction.Token, "write_text"));

        var merged = HeldFiles.Corrected(held.Root, Replays(held), correction.Files, MaxBatchedWrites);

        if (merged is not { IsOk: true, Value: { } files })
            return Task.FromResult(merged.Error?.Render() ?? string.Empty);

        var overwrite = options.Overwrite || (held.Overwrite && files.Length == held.Targets.Count);
        var imports = correction.Usings is { Length: > 0 } usings ? usings : held.Usings;

        return WrittenMany(workspace, null, null, false, correction.AllowEmpty, files, options with { Overwrite = overwrite }, held.Root, imports, cancellationToken);
    }
}

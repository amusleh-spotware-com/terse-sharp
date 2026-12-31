using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class FileDeletion
{
    public const string Final = "  undo_last_change cannot bring it back";

    public static async Task<Result<string>> DeletedAsync(LoadedWorkspace workspace, string path, string full, CancellationToken cancellationToken)
    {
        var deleted = await DeletedFile.ReadAsync(full, cancellationToken).ConfigureAwait(false);
        var solution = workspace.Solution;
        DocumentId[] documents = [.. solution.GetDocumentIdsWithFilePath(full).Where(solution.ContainsDocument)];

        if (documents is not [] && await UncompiledAsync(workspace, documents, cancellationToken).ConfigureAwait(false) is { IsOk: false } refused)
            return refused;

        if (await FileRetirement.DeleteAsync(full, cancellationToken).ConfigureAwait(false) is { } failure)
            return await KeptAsync(workspace, path + " was not deleted: " + failure, documents is not [], cancellationToken).ConfigureAwait(false);

        workspace.Drop(full, deleted);

        return Result.Ok("write_text deleted  " + path + (deleted is null ? "  over 1 MB" + Final : string.Empty));
    }

    public static DocumentInfo Described(LoadedWorkspace.DocumentRevision revision) => DocumentInfo.Create(
        revision.Id,
        revision.Name,
        revision.Folders,
        loader: TextLoader.From(TextAndVersion.Create(revision.Text, VersionStamp.Create(), revision.FilePath)),
        filePath: revision.FilePath);

    private static Task<Result<string>> UncompiledAsync(LoadedWorkspace workspace, DocumentId[] documents, CancellationToken cancellationToken) => EditGate.ApplyAsync(
        workspace,
        workspace.Solution.RemoveDocuments([.. documents]),
        documents,
        new EditOptions("write_text", DryRun: false, AllowErrors: true),
        cancellationToken);

    private static async Task<Result<string>> KeptAsync(LoadedWorkspace workspace, string reason, bool isCompiled, CancellationToken cancellationToken)
    {
        if (isCompiled)
            await workspace.UndoAsync(cancellationToken).ConfigureAwait(false);

        return Result.Fail<string>(Errors.EditConflict(reason));
    }
}

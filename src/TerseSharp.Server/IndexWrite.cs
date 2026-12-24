using System.Text;

namespace TerseSharp.Server;

internal readonly record struct StageRequest(LoadedWorkspace Workspace, string Path, string Content, bool DryRun, bool Verbose, bool AllowPolicy = false)
{
    public string Root => Workspace.Root;
}

internal static class IndexWrite
{
    private const string RegularFile = "100644";

    private const string LiteralPathspecs = "--literal-pathspecs";

    public static async Task<string> StageAsync(StageRequest request, CancellationToken cancellationToken)
    {
        if (Relative(request.Root, request.Path) is not { } relative)
            return Errors.OutOfWorkspace(request.Path).Render();

        var before = await IndexedAsync(request.Root, relative, cancellationToken).ConfigureAwait(false);
        var policy = await PolicyAsync(request, relative, before, cancellationToken).ConfigureAwait(false);

        if (request.DryRun)
            return policy.Prefixed(true, "dryRun stage  " + relative + "  changedLines=" + Changed(before, request.Content) + "\n" + UnifiedDiff.Between(relative, before, request.Content));

        if (policy.Blocks)
            return Errors.PolicyViolation(policy).Render();

        var staged = await ApplyAsync(request.Root, relative, request.Content, cancellationToken).ConfigureAwait(false);

        return !staged.IsOk
            ? staged.Error!.Render()
            : policy.Prefixed(false, "staged  " + relative + "  changedLines=" + Changed(before, request.Content) + "  working tree untouched" + (request.Verbose ? "\n" + UnifiedDiff.Between(relative, before, request.Content) : string.Empty));
    }

    private static async Task<string> IndexedAsync(string root, string relative, CancellationToken cancellationToken)
    {
        var indexed = await GitRunner.ShowAsync(root, string.Empty, relative, cancellationToken).ConfigureAwait(false);

        return indexed.IsOk ? indexed.Value! : string.Empty;
    }

    public static async Task<string> UnstageAsync(string root, string path, string reference, CancellationToken cancellationToken)
    {
        if (Relative(root, path) is not { } relative)
            return Errors.OutOfWorkspace(path).Render();

        var reset = await GitRunner.ReadAsync(root, [LiteralPathspecs, "reset", "-q", "--end-of-options", reference, "--", relative], cancellationToken).ConfigureAwait(false);

        return reset.IsOk
            ? "unstaged  " + relative + "  index entry is " + reference + "'s again, working tree untouched"
            : reset.Error!.Render();
    }

    private static async Task<Result<string>> ApplyAsync(string root, string relative, string content, CancellationToken cancellationToken)
    {
        var prefix = await GitRunner.ReadAsync(root, ["rev-parse", "--show-prefix"], cancellationToken).ConfigureAwait(false);

        if (!prefix.IsOk)
            return prefix;

        var blob = await BlobAsync(root, relative, content, cancellationToken).ConfigureAwait(false);

        if (!blob.IsOk)
            return blob;

        var mode = await ModeAsync(root, relative, cancellationToken).ConfigureAwait(false);
        var entry = string.Create(CultureInfo.InvariantCulture, $"{mode},{blob.Value!.AsSpan().Trim()},{prefix.Value!.AsSpan().Trim()}{relative}");

        return await GitRunner.ReadAsync(root, ["update-index", "--add", "--cacheinfo", entry], cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Result<string>> BlobAsync(string root, string relative, string content, CancellationToken cancellationToken)
    {
        var blob = Path.Join(Path.GetTempPath(), "terse-stage-" + Guid.NewGuid().ToString("N") + ".blob");

        try
        {
            await File.WriteAllBytesAsync(blob, Encoding.UTF8.GetBytes(content), cancellationToken).ConfigureAwait(false);

            return await GitRunner.ReadAsync(root, ["hash-object", "-w", "--path=" + relative, blob], cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(blob);
        }
    }

    private static async Task<string> ModeAsync(string root, string relative, CancellationToken cancellationToken)
    {
        var listed = await GitRunner.ReadAsync(root, [LiteralPathspecs, "ls-files", "--stage", "--", relative], cancellationToken).ConfigureAwait(false);
        var line = listed.IsOk ? listed.Value!.AsSpan().Trim() : default;
        var space = line.IndexOf(' ');

        return space > 0 ? new string(line[..space]) : RegularFile;
    }

    private static string? Relative(string root, string path)
    {
        var full = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(root, path));

        return PathBoundary.Contains(root, full) ? Path.GetRelativePath(root, full).Replace('\\', '/') : null;
    }

    private static string Changed(string before, string after) =>
        UnifiedDiff.ChangedLines(before, after).ToString(CultureInfo.InvariantCulture);

    private static Task<PolicyVerdict> PolicyAsync(StageRequest request, string relative, string before, CancellationToken cancellationToken) =>
            TextPolicyGate.EvaluateAsync(request.Workspace, [new PolicySource(Path.GetFullPath(Path.Combine(request.Root, relative)), before, request.Content)], request.AllowPolicy, cancellationToken);
}

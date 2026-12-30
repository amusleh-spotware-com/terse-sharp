using System.Buffers;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class GlobalAliases
{
    public const string StaticUsing = "static";

    private static readonly ConditionalWeakTable<Project, HashSet<string>> Scanned = [];

    private static ReadOnlySpan<byte> Blank => " \t\r\n\v\f\u001A"u8;

    public static async Task<IReadOnlySet<string>?> OfAsync(Project project, CancellationToken cancellationToken)
    {
        if (Scanned.TryGetValue(project, out var known))
            return known;

        if (project.Documents.Any(static document => document.FilePath is not { Length: > 0 }))
            return null;

        try
        {
            var aliases = await ScannedAsync(project, cancellationToken).ConfigureAwait(false);

            Scanned.AddOrUpdate(project, aliases);

            return aliases;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static IEnumerable<string> Declared(SyntaxNode root) => root
        .DescendantNodes(static node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
        .OfType<UsingDirectiveSyntax>()
        .Select(static directive => directive.StaticKeyword.RawKind is 0 ? directive.Alias?.Name.Identifier.ValueText : StaticUsing)
        .OfType<string>();

    internal static bool MayHold(ReadOnlySpan<byte> text)
    {
        if (text is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..])
            return true;

        var rest = text;

        while (rest.IndexOf("global"u8) is var at and >= 0)
        {
            rest = rest[(at + "global"u8.Length)..];

            if (rest.TrimStart(Blank) is [(byte)'u' or (byte)'/' or (byte)'#' or >= 0x80, ..])
                return true;
        }

        return false;
    }

    private static async Task<HashSet<string>> ScannedAsync(Project project, CancellationToken cancellationToken)
    {
        HashSet<string> aliases = [with(StringComparer.Ordinal)];
        var gate = new Lock();

        await Parallel.ForEachAsync(project.Documents, ParallelWork.Options(cancellationToken), async (document, token) =>
        {
            if (!await MayHoldAsync(document.FilePath, token).ConfigureAwait(false) || await document.GetSyntaxRootAsync(token).ConfigureAwait(false) is not { } root)
                return;

            lock (gate)
                aliases.UnionWith(Declared(root));
        }).ConfigureAwait(false);

        return aliases;
    }

    private static async ValueTask<bool> MayHoldAsync(string? path, CancellationToken cancellationToken)
    {
        if (path is null)
            return true;

        using var file = File.OpenHandle(path, options: FileOptions.Asynchronous | FileOptions.SequentialScan);
        var length = checked((int)RandomAccess.GetLength(file));
        var buffer = ArrayPool<byte>.Shared.Rent(length);

        try
        {
            var filled = 0;

            while (filled < length && await RandomAccess.ReadAsync(file, buffer.AsMemory(filled, length - filled), filled, cancellationToken).ConfigureAwait(false) is var read and > 0)
                filled += read;

            return MayHold(buffer.AsSpan(0, filled));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}

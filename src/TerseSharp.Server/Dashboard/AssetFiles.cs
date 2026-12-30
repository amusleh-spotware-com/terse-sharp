using System.Collections.Frozen;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace TerseSharp.Server.Dashboard;

internal sealed class AssetFiles
{
    public const string Index = "/index.html";

    private const string Packed = ".br";
    private const string ImportMap = "<script type=\"importmap\">";
    private const string ScriptEnd = "</script>";

    private static readonly FrozenDictionary<string, string> Types = new Dictionary<string, string>
    {
        [".html"] = "text/html; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".json"] = "application/json; charset=utf-8",
        [".wasm"] = "application/wasm",
        [".svg"] = "image/svg+xml",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private readonly FrozenDictionary<string, string> files;

    private AssetFiles(FrozenDictionary<string, string> files, string scriptHash)
    {
        this.files = files;
        ScriptHash = scriptHash;
    }

    public string ScriptHash { get; }

    public static string Folder { get; } = Path.Join(AppContext.BaseDirectory, "dashboard");

    public static async Task<AssetFiles?> LoadAsync(string folder, CancellationToken cancellationToken)
    {
        if (!File.Exists(Path.Join(folder, "index.html" + Packed)))
            return null;

        var files = Directory.EnumerateFiles(folder, "*" + Packed, SearchOption.AllDirectories)
            .ToFrozenDictionary(path => "/" + Path.GetRelativePath(folder, path).Replace('\\', '/')[..^Packed.Length], StringComparer.Ordinal);
        var index = Encoding.UTF8.GetString(await PlainAsync(files[Index], cancellationToken).ConfigureAwait(false));

        return new(files, Hashed(index));
    }

    public Asset? Find(string path) => files.TryGetValue(path, out var file)
        ? new(file, Types.GetValueOrDefault(Path.GetExtension(path), "application/octet-stream"), path.StartsWith("/_framework/", StringComparison.Ordinal))
        : null;

    public static async Task<byte[]> PlainAsync(string packed, CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(packed, cancellationToken).ConfigureAwait(false);
        using var plain = new MemoryStream();
        var source = new BrotliStream(new MemoryStream(bytes, writable: false), CompressionMode.Decompress);

        await using (source.ConfigureAwait(false))
            await source.CopyToAsync(plain, cancellationToken).ConfigureAwait(false);

        return plain.ToArray();
    }

    private static string Hashed(string index)
    {
        var start = index.IndexOf(ImportMap, StringComparison.Ordinal);

        if (start < 0)
            return string.Empty;

        var script = index[(start + ImportMap.Length)..];
        var end = script.IndexOf(ScriptEnd, StringComparison.Ordinal);

        return end < 0 ? string.Empty : Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(script[..end].ReplaceLineEndings("\n"))));
    }
}

internal sealed record Asset(string Path, string Type, bool Fingerprinted);

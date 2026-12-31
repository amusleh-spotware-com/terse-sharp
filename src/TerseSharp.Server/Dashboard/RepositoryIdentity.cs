using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace TerseSharp.Server.Dashboard;

internal static class RepositoryIdentity
{
    private const int HashCharacters = 10;
    private const int MaxNameCharacters = 40;

    private static readonly ConcurrentDictionary<string, string> Keys = new(StringComparer.Ordinal);

    public static async Task<string> FindAsync(string directory, CancellationToken cancellationToken)
    {
        var start = PathBoundary.RealDirectory(Path.TrimEndingDirectorySeparator(directory));
        var checkout = Checkout(new DirectoryInfo(start));

        return checkout is null
            ? start
            : PathBoundary.RealDirectory(await LinkedWorktree.MainCheckoutAsync(checkout, cancellationToken).ConfigureAwait(false) ?? checkout);
    }

    public static bool IsInCheckout(string path) => Checkout(new DirectoryInfo(path)) is not null;

    public static string Key(string repository) => Keys.GetOrAdd(repository, static named => string.Concat(Safe(Name(Folded(named))), "-", Hash(named)));

    public static string Name(string repository) => Path.GetFileName(Path.TrimEndingDirectorySeparator(repository)) is { Length: > 0 } name
        ? name
        : repository;

    private static string? Checkout(DirectoryInfo directory)
    {
        for (var current = directory; current is not null; current = current.Parent)
        {
            if (Path.Exists(Path.Join(current.FullName, ".git")))
                return current.FullName;
        }

        return null;
    }

    private static string Hash(string repository) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Folded(repository))))[..HashCharacters];

    private static string Folded(string repository) => OperatingSystem.IsLinux() ? repository : repository.ToUpperInvariant();

    private static string Safe(string name) => string.Create(Math.Min(name.Length, MaxNameCharacters), name, static (target, source) =>
    {
        for (var index = 0; index < target.Length; index++)
            target[index] = char.IsAsciiLetterOrDigit(source[index]) ? source[index] : '-';
    });
}

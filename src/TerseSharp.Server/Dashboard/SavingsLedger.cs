using System.Collections.Frozen;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TerseSharp.Server.Dashboard;

internal sealed partial class SavingsLedger
{
    public const int MaxReadCharacters = 100_000;
    public const int MaxShellCharacters = 30_000;

    private const int MostBytesPerCharacter = 4;
    private const string Clipped = "next: startLine=";
    private const string AnotherVersion = "ref";

    private static readonly FrozenSet<string> Shelled =
        FrozenSet.ToFrozenSet(["build", "run_tests", "rerun_failed", "list_tests", "clean"], StringComparer.Ordinal);

    private static readonly FrozenSet<string> ByArgument =
        FrozenSet.ToFrozenSet(["get_file_outline", "read_text", "xaml_outline", "xaml_codebehind", "razor_outline", "razor_codebehind", "resx_get"], StringComparer.Ordinal);

    private static readonly FrozenSet<string> ByAnswer =
        FrozenSet.ToFrozenSet(["get_symbol", "get_symbol_source"], StringComparer.Ordinal);

    private static readonly string[] Partial = ["startLine", "endLine", "lines", "ranges", "tail", "section", "select", "columns", "headings"];

    private readonly Lock gate = new();
    private readonly Dictionary<string, long> left = [with(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase)];

    public static bool Measures(string tool) => Shelled.Contains(tool) || ByArgument.Contains(tool) || ByAnswer.Contains(tool);

    public static long? Printed(string tool, long characters) =>
        Shelled.Contains(tool) && characters > 0 ? Math.Min(characters, MaxShellCharacters) : null;

    public async Task<long?> BaselineAsync(string tool, IDictionary<string, JsonElement> arguments, string answer, string root, CancellationToken cancellationToken)
    {
        FileInfo[] files = [.. Paths(tool, arguments, answer).Select(path => Existing(path, root)).OfType<FileInfo>().DistinctBy(static file => file.FullName)];

        if (files is [] || Passed(arguments, AnotherVersion))
            return null;

        var sizes = await Task.WhenAll(files.Select(file => CharactersAsync(file, cancellationToken))).ConfigureAwait(false);
        var returnedOnly = Partial.Any(name => Passed(arguments, name)) || answer.Contains(Clipped, StringComparison.Ordinal);

        return Credited(files.Zip(sizes, static (file, size) => KeyValuePair.Create(file.FullName, size)), returnedOnly ? answer.Length : long.MaxValue);
    }

    private static IEnumerable<string> Paths(string tool, IDictionary<string, JsonElement> arguments, string answer) => tool switch
    {
        _ when ByArgument.Contains(tool) => [.. Texts(arguments, "path"), .. Texts(arguments, "paths")],
        _ when ByAnswer.Contains(tool) => Declaring().Matches(answer).Select(static match => match.Groups["path"].Value),
        _ => [],
    };

    private long Credited(IEnumerable<KeyValuePair<string, long>> files, long most)
    {
        var credited = 0L;

        lock (gate)
        {
            foreach (var (path, size) in files)
            {
                var available = left.GetValueOrDefault(path, size);
                var taken = Math.Min(available, most - credited);

                left[path] = available - taken;
                credited += taken;
            }
        }

        return credited;
    }

    private static async Task<long> CharactersAsync(FileInfo file, CancellationToken cancellationToken)
    {
        if (file.Length > MaxReadCharacters * MostBytesPerCharacter)
            return MaxReadCharacters;

        try
        {
            return Math.Min(Encoding.UTF8.GetCharCount(await File.ReadAllBytesAsync(file.FullName, cancellationToken).ConfigureAwait(false)), MaxReadCharacters);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static bool Passed(IDictionary<string, JsonElement> arguments, string name) =>
        arguments.TryGetValue(name, out var value) && value.ValueKind is not (JsonValueKind.False or JsonValueKind.Null);

    private static IEnumerable<string> Texts(IDictionary<string, JsonElement> arguments, string name) => arguments.TryGetValue(name, out var value)
        ? Texts(value)
        : [];

    private static IEnumerable<string> Texts(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => [value.GetString() ?? string.Empty],
        JsonValueKind.Array => value.EnumerateArray().SelectMany(Texts),
        _ => [],
    };

    private static FileInfo? Existing(string path, string root)
    {
        try
        {
            return path.Length > 0 && new FileInfo(Path.GetFullPath(path, root)) is { Exists: true } file ? file : null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^(?:at )?(?<path>(?:[A-Za-z]:)?[^:\r\n]+\.(?:cs|razor|cshtml|xaml|axaml)):\d", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Declaring();
}

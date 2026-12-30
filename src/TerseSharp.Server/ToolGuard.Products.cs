using System.Text.RegularExpressions;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private readonly record struct Product(string[] Files, string[] Named, bool Built);

    private static Product Produced(string pipeline)
    {
        var built = Array.Exists(Builders, builder => Mentions(pipeline, builder));

        return new([.. WrittenBy(pipeline)], built ? [.. NamedOutputs(pipeline)] : [], built);
    }

    private static bool Feeds(Product product, string pipeline, bool read) =>
        ShowsBuild(product, pipeline, read)
        || Array.Exists(product.Files, file => Touches(pipeline, file))
        || Array.Exists(product.Named, name => Reaches(pipeline, name));

    private static bool ShowsBuild(Product product, string pipeline, bool read) =>
        product.Built && (read ? BuildOutput() : BuildFile()).IsMatch(pipeline);

    private static IEnumerable<string> NamedOutputs(string pipeline) => OutputOption().Matches(pipeline)
        .Select(static match => Path.GetFileName(match.Groups["value"].Value.TrimEnd(PathSeparators)))
        .Where(static name => name is not ("" or "." or ".."));

    private static bool Reaches(string pipeline, string name) => name.Contains(' ')
        ? Mentions(pipeline, name)
        : Array.Exists(Tokens(pipeline), token => Array.Exists(token.Split(PathSeparators), part => part.Equals(name, StringComparison.OrdinalIgnoreCase) || Matches(part, name)));

    [GeneratedRegex("""
        (?:(?:LogFile(?:Name|Prefix)?|OutputPath|OutDir|ArtifactsPath|CoverletOutput)=|(?<!\S)(?:--(?:results-directory|output|artifacts-path|diag)|[-/]{1,2}(?:bl|binaryLogger)|-[od])[ =:]+)(?:"(?<value>[^"]+)"|'(?<value>[^']+)'|(?<value>[^\s"';|&>]+))
        """, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OutputOption();

    [GeneratedRegex("""
        \.(?:trx|binlog|coverage|dll|pdb)\b|\bcoverage\.|\bTestResults\b|(?<=^|[\s"'=/\\])(?:obj(?=[/\\\s"']|$)|bin(?=[/\\]?(?:[\s"']|$)|[/\\](?:Debug|Release|net\d|x\d\d|Any|arm|\*)))
        """, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BuildOutput();

    [GeneratedRegex("""
        \.(?:trx|binlog|coverage)\b|\bcoverage\.|\bTestResults\b|(?<=^|[\s"'=/\\])(?:obj|bin)[/\\](?:Debug|Release|net\d|x\d\d|Any|arm|\*)
        """, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BuildFile();
}

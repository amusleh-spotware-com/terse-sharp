using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class LoadedBuild
{
    private const string OrGreater = "_OR_GREATER";

    public static string Describe(ParseOptions? options)
    {
        var symbols = options?.PreprocessorSymbolNames.ToArray() ?? [];
        var framework = Array.FindLast(symbols, IsFramework);
        var configuration = Array.FindLast(symbols, static symbol => symbol is "DEBUG" or "RELEASE");

        return string.Join(' ', new[] { framework, configuration }.OfType<string>());
    }

    private static bool IsFramework(string symbol) =>
        symbol.StartsWith("NET", StringComparison.Ordinal)
        && !symbol.EndsWith(OrGreater, StringComparison.Ordinal)
        && symbol.AsSpan().ContainsAnyInRange('0', '9');
}

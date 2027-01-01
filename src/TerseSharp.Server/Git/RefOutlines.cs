using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace TerseSharp.Server.Git;

internal static class RefOutlines
{
    private static readonly ConditionalWeakTable<string, ConcurrentDictionary<Asked, string>> Known = [];

    public static string Of(string text, string label, OutlineOptions options) =>
        Known.GetOrCreateValue(text).GetOrAdd(new(label, options), static (asked, source) => Read(asked, source), text);

    private static string Read(Asked asked, string text) => Tools.NavigationTools.Unwrap(OutlineService.FromText(
        asked.Label,
        text,
        asked.Options.Signatures,
        asked.Options.Ids,
        asked.Options.Usings,
        asked.Options.ParameterNames,
        asked.Options.Contains,
        asked.Options.All));

    private readonly record struct Asked(string Label, OutlineOptions Options);
}

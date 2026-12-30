using System.IO.Enumeration;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static List<Judgement>? Fresh(List<Judgement> judged)
    {
        List<Product> removed = [];
        List<Judgement> fresh = [with(judged.Count)];

        foreach (var entry in judged)
        {
            var stale = !entry.Verdict.Denied && removed.Exists(product => Feeds(product, entry.Pipeline.Text, entry.Raw.Denied));

            if (stale && !entry.Raw.Denied)
                return null;

            fresh.Add(stale ? entry with { Verdict = entry.Raw } : entry);
            removed.AddRange(fresh[^1].Verdict.Denied ? [Produced(entry.Pipeline.Text)] : []);
        }

        return fresh;
    }

    private static IEnumerable<string> WrittenBy(string pipeline) => Stages(pipeline)
        .SelectMany(static stage => Files(stage.Text).Select(static redirect => redirect.Target).Concat(WriterOperands(Command(stage.Text))))
        .Select(static target => Path.GetFileName(target))
        .Where(static name => name.Length > 0);

    private static IEnumerable<string> BeforeRedirects(string[] tokens) => tokens.TakeWhile(static token => RedirectOperatorLength(token) is 0);

    private static bool Touches(string pipeline, string file) =>
        Mentions(pipeline, file) || Array.Exists(Tokens(pipeline), token => Matches(token, file));

    private static bool Matches(ReadOnlySpan<char> token, string file) =>
        token.ContainsAny('*', '?') && FileSystemName.MatchesSimpleExpression(Path.GetFileName(token), file);
}

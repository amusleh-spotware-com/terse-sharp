using System.Collections.Immutable;
using System.Text;

namespace TerseSharp.Core.CodeRules;

internal static class DateFormat
{
    public static ImmutableArray<FormatRun> Runs(string format)
    {
        var runs = ImmutableArray.CreateBuilder<FormatRun>();
        var at = 0;

        while (at < format.Length)
        {
            var end = EndOf(format, at);

            if (format[at] is not ('\'' or '"' or '\\' or '%'))
                runs.Add(new(format[at..end], at, end - at));

            at = end;
        }

        return runs.ToImmutable();
    }

    public static string Rewritten(string format, ImmutableArray<FormatRun> runs)
    {
        var text = new StringBuilder(format.Length + runs.Length);
        var at = 0;

        foreach (var run in runs)
        {
            text.Append(format, at, run.Start - at).Append(run.Text);
            at = run.End;
        }

        return text.Append(format, at, format.Length - at).ToString();
    }

    public static string Quoted(string format) => format.AsSpan().ContainsAny('\\', '"')
        ? "@\"" + format.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
        : "\"" + format + "\"";

    private static int EndOf(string format, int at) => format[at] switch
    {
        '\'' or '"' => After(format, format.IndexOf(format[at], at + 1)),
        '\\' => Math.Min(at + 2, format.Length),
        var letter when char.IsAsciiLetter(letter) => EndOfRun(format, at),
        _ => at + 1,
    };

    private static int After(string format, int closing) => closing < 0 ? format.Length : closing + 1;

    private static int EndOfRun(string format, int at)
    {
        var length = format.AsSpan(at).IndexOfAnyExcept(format[at]);

        return length < 0 ? format.Length : at + length;
    }
}

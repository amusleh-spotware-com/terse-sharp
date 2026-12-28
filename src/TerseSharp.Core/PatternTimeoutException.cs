using System.Text.RegularExpressions;

namespace TerseSharp.Core;

public sealed class PatternTimeoutException(string path, RegexMatchTimeoutException timeout)
    : TimeoutException(timeout.Message, timeout)
{
    public TerseError Error { get; } = Errors.Timeout(
        string.Create(
            CultureInfo.InvariantCulture,
            $"the expression '{timeout.Pattern}' ran past its {timeout.MatchTimeout.TotalSeconds} s limit in {path}, so the search stopped and no match is shown"),
        "simplify the expression - a quantifier inside a repeated group, as in (a+)+, tries every way to split a line, and without $, lookaround or a back-reference it runs with no such limit - or leave that file out with glob= or exclude=");
}

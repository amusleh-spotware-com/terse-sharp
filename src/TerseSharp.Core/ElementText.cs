using System.Text;

namespace TerseSharp.Core;

internal struct ElementText
{
    private string? only;
    private StringBuilder? joined;

    public void Add(string text)
    {
        if (only is null)
            only = text;
        else
            joined = (joined ?? new StringBuilder(only)).Append(text);
    }

    public override readonly string ToString() => joined?.ToString() ?? only ?? string.Empty;
}

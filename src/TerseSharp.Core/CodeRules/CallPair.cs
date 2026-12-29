namespace TerseSharp.Core.CodeRules;

internal sealed record CallPair(string Opening, string Closing)
{
    private const string Arrow = "->";

    private const string Subscribes = "+=";

    private const string Unsubscribes = "-=";

    public bool IsOperator => Opening is Subscribes;

    public static CallPair? Parse(string text)
    {
        var arrow = text.IndexOf(Arrow, StringComparison.Ordinal);

        if (arrow < 0)
            return null;

        var opening = text.AsSpan(0, arrow).Trim();
        var closing = text.AsSpan(arrow + Arrow.Length).Trim();

        return IsOperatorPair(opening, closing) || (ConventionText.IsName(opening) && ConventionText.IsName(closing)) ? new(opening.ToString(), closing.ToString()) : null;
    }

    private static bool IsOperatorPair(ReadOnlySpan<char> opening, ReadOnlySpan<char> closing) => opening is Subscribes && closing is Unsubscribes;
}

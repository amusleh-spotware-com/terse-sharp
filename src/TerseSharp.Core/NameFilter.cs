namespace TerseSharp.Core;

public delegate bool TermMatch<in TState>(TState state, ReadOnlySpan<char> term);

public static class NameFilter
{
    public const char Separator = '|';

    public static bool Matches(string name, string? filter) => AnyTerm(filter, name, static (candidate, term) => candidate.AsSpan().Contains(term, StringComparison.OrdinalIgnoreCase));

    public static bool AnyTerm<TState>(string? filter, TState state, TermMatch<TState> match)
    {
        if (filter is not { Length: > 0 })
            return true;

        var text = filter.AsSpan();

        foreach (var range in text.Split(Separator))
        {
            var term = text[range].Trim();

            if (term.Length > 0 && match(state, term))
                return true;
        }

        return false;
    }
}

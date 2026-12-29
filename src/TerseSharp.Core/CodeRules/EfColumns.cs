using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct EfColumnSize(string Name, int Length, int Scale)
{
    private const int Unsized = -1;

    private static readonly ImmutableArray<string> Integers = ["tinyint", "smallint", "int", "integer", "bigint"];

    private int Rank => Length is Unsized ? Integers.IndexOf(Name) : Unsized;

    public static EfColumnSize From(string type)
    {
        var open = type.IndexOf('(', StringComparison.Ordinal);

        if (open < 0)
            return new(type.Trim(), Unsized, 0);

        var inner = type.AsSpan(open + 1).TrimEnd(") ");
        var comma = inner.IndexOf(',');

        return comma < 0
            ? new(type[..open].Trim(), Number(inner), 0)
            : new(type[..open].Trim(), Number(inner[..comma]), Number(inner[(comma + 1)..]));
    }

    public bool IsSmallerThan(EfColumnSize old) => IsLowerThan(old) || (IsSizedLike(old) && IsTighterThan(old));

    private bool IsLowerThan(EfColumnSize old) => Rank >= 0 && Rank < old.Rank;

    private bool IsSizedLike(EfColumnSize old) =>
        Length >= 0 && old.Length >= 0 && string.Equals(Name, old.Name, StringComparison.OrdinalIgnoreCase);

    private bool IsTighterThan(EfColumnSize old) => Scale < old.Scale || Length - Scale < old.Length - old.Scale;

    private static int Number(ReadOnlySpan<char> text)
    {
        if (text.Trim() is "max")
            return int.MaxValue;

        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : Unsized;
    }
}

internal static class EfColumns
{
    private const int Nowhere = -1;

    public static string? Text(InvocationExpressionSyntax call, string name, int at = Nowhere) =>
        (Argument(call, name, at) as LiteralExpressionSyntax)?.Token.Value as string;

    public static bool IsNarrowed(InvocationExpressionSyntax alter)
    {
        if (Text(alter, "type") is not { } type || Text(alter, "oldType") is not { } old)
            return false;

        return EfColumnSize.From(type).IsSmallerThan(EfColumnSize.From(old)) || (old is "text" && IsShortened(alter));
    }

    private static bool IsShortened(InvocationExpressionSyntax alter) =>
        Number(alter, "maxLength") is { } length && (Number(alter, "oldMaxLength") ?? int.MaxValue) > length;

    private static int? Number(InvocationExpressionSyntax call, string name) =>
        (Argument(call, name, Nowhere) as LiteralExpressionSyntax)?.Token.Value as int?;

    private static ExpressionSyntax? Argument(InvocationExpressionSyntax call, string name, int at)
    {
        var arguments = call.ArgumentList.Arguments;
        var named = arguments.FirstOrDefault(argument => string.Equals(argument.NameColon?.Name.Identifier.ValueText, name, StringComparison.Ordinal));

        if (named is not null)
            return named.Expression;

        return at >= 0 && at < arguments.Count && arguments[at].NameColon is null ? arguments[at].Expression : null;
    }
}

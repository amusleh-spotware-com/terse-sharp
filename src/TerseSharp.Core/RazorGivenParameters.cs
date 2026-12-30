namespace TerseSharp.Core;

internal static class RazorGivenParameters
{
    private const string BindPrefix = "@bind-";

    public static bool Holds(RazorElement element, string parameter) =>
        element.Attribute(parameter) is not null || element.Attributes.Any(attribute => attribute.Name is "@attributes" || IsBound(attribute.Name, parameter));

    private static bool IsBound(ReadOnlySpan<char> attribute, ReadOnlySpan<char> parameter)
    {
        if (!attribute.StartsWith(BindPrefix, StringComparison.Ordinal))
            return false;

        var target = attribute[BindPrefix.Length..];
        var bound = target.IndexOf(':') is >= 0 and var end ? target[..end] : target;

        return parameter.StartsWith(bound, StringComparison.Ordinal) && parameter[bound.Length..] is "" or "Changed" or "Expression";
    }
}

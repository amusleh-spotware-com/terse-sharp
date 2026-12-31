namespace TerseSharp.Core;

internal static class ResxDesignerText
{
    public static string? PathOf(ResxFamily family) => family.Designer is { } designer
        ? Path.Combine(Path.GetDirectoryName(family.Neutral.Path) ?? string.Empty, Path.GetFileName(designer))
        : null;

    public static string[] Undeclared(ResxFamily family, ResxEntries neutral)
    {
        if (PathOf(family) is not { } path)
            return [];

        try
        {
            using var content = PooledBytes.Read(path);
            using var text = DecodedText.AsRead(content.Span);
            var designer = text.Memory;

            return [.. KeyTokens.UnseenIn(designer.Span, neutral.Translatable.Select(static entry => entry.Name).Where(IsIdentifier)).Where(name => !designer.Span.Contains(name, StringComparison.Ordinal))];
        }
        catch (IOException)
        {
            return [];
        }
    }

    private static bool IsIdentifier(string name) =>
        name.Length > 0 && (char.IsLetter(name[0]) || name[0] is '_') && name.All(character => char.IsLetterOrDigit(character) || character is '_');
}

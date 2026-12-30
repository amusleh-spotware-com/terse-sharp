using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class SpaceName
{
    public static string[] Segments(NameSyntax name)
    {
        var segments = new string[Count(name)];
        var current = name;

        for (var index = segments.Length - 1; index >= 0; index--)
        {
            segments[index] = Last(current);
            current = (current as QualifiedNameSyntax)?.Left ?? current;
        }

        return segments;
    }

    private static int Count(NameSyntax name)
    {
        var count = 1;

        for (var current = name; current is QualifiedNameSyntax { Left: var left }; current = left)
            count++;

        return count;
    }

    private static string Last(NameSyntax name) => name switch
    {
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax aliased => aliased.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => string.Empty,
    };
}

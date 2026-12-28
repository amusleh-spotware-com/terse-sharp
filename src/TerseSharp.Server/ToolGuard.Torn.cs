using System.Buffers;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static readonly SearchValues<char> BracketsAndBlanks = SearchValues.Create("(){} \t");

    private static bool Torn(string part) => !Bracketed(part) && (Severed(part) || Depth(part) is not 0);

    private static bool Severed(string part) => part is [.., '\\'] || FirstWord(part) is "case" or "esac";

    private static bool Bracketed(string part) => part.AsSpan().IndexOfAnyExcept(BracketsAndBlanks) < 0;

    private static int Depth(string text)
    {
        var depth = 0;

        foreach (var stage in Stages(Sealed(text)))
            depth += Nesting(stage.Text) + Brackets(stage.Text);

        return depth;
    }

    private static int Brackets(ReadOnlySpan<char> text) =>
        text.Count('(') + text.Count('{') - text.Count(')') - text.Count('}');

    private static bool Shifts(string part)
    {
        var bare = part.Trim('(', ')', '{', '}', ' ');

        return bare.Length is 0 || Moving(bare) || Exits(bare);
    }
}

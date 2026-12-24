using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public static class ToolSurfaceBudget
{
    public const int Advertised = 31100;

    public const int RunTestsHeadroom = 930;

    public const int WriteTextHeadroom = 950;

    public const int EditTextHeadroom = 1000;

    public const int SearchRegexHeadroom = 850;

    public const int SearchTextHeadroom = 820;

    public const int GetSymbolSourceHeadroom = 500;

    private const string Suffix = "Headroom";

    public static async Task<DeclaredBudget?> DeclaredAsync(Solution solution, CancellationToken cancellationToken)
    {
        foreach (var project in solution.Projects)
        {
            var compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);

            if (compilation?.GetTypeByMetadataName(typeof(ToolSurfaceBudget).FullName!) is { } type)
                return Read(type);
        }

        return null;
    }

    private static DeclaredBudget? Read(INamedTypeSymbol type)
    {
        int? advertised = null;
        List<SurfaceHeadroom> headrooms = [];

        foreach (var member in type.GetMembers())
        {
            switch (member)
            {
                case IFieldSymbol { IsConst: true, ConstantValue: int tokens, Name: nameof(Advertised) }:
                    advertised = tokens;
                    break;
                case IFieldSymbol { IsConst: true, ConstantValue: int tokens, Name: var name } when IsHeadroom(name):
                    headrooms.Add(new SurfaceHeadroom(ToolName(name.AsSpan(0, name.Length - Suffix.Length)), tokens));
                    break;
            }
        }

        return advertised is { } budget ? new DeclaredBudget(budget, headrooms) : null;
    }

    private static bool IsHeadroom(ReadOnlySpan<char> name) =>
        name.Length > Suffix.Length && name.EndsWith(Suffix, StringComparison.Ordinal);

    private static string ToolName(ReadOnlySpan<char> stem)
    {
        var buffer = stem.Length <= 64 ? stackalloc char[128] : new char[stem.Length * 2];
        var written = 0;

        for (var index = 0; index < stem.Length; index++)
        {
            if (index > 0 && char.IsAsciiLetterUpper(stem[index]))
                buffer[written++] = '_';

            buffer[written++] = char.ToLowerInvariant(stem[index]);
        }

        return new string(buffer[..written]);
    }
}

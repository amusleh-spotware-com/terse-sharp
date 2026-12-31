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
    private const string Space = "TerseSharp.Core";
    private const string FullName = Space + "." + nameof(ToolSurfaceBudget);

    private static readonly string[] Words = [nameof(ToolSurfaceBudget)];

    public static async Task<DeclaredBudget?> DeclaredAsync(LoadedWorkspace workspace, CancellationToken cancellationToken)
    {
        foreach (var document in await WordHolders.OfAsync(workspace, workspace.Solution, Words, cancellationToken).ConfigureAwait(false))
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root
                && WrittenConstants.TypeIn(root, Space, nameof(ToolSurfaceBudget)) is { } type)
            {
                return WrittenConstants.IntegersOf(type) is { } written ? Read(written) : await CompiledAsync(document.Project, cancellationToken).ConfigureAwait(false);
            }
        }

        return null;
    }

    public static async Task<DeclaredBudget?> DeclaredAsync(Solution solution, CancellationToken cancellationToken)
    {
        foreach (var project in solution.Projects)
        {
            if (await CompiledAsync(project, cancellationToken).ConfigureAwait(false) is { } budget)
                return budget;
        }

        return null;
    }

    private static async Task<DeclaredBudget?> CompiledAsync(Project project, CancellationToken cancellationToken) =>
        (await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false))?.GetTypeByMetadataName(FullName) is { } type
            ? Read([.. type.GetMembers().Select(Integer).OfType<NamedInteger>()])
            : null;

    private static NamedInteger? Integer(ISymbol member) =>
        member is IFieldSymbol { IsConst: true, ConstantValue: int value } ? new(member.Name, value) : null;

    private static DeclaredBudget? Read(NamedInteger[] constants)
    {
        int? advertised = null;
        List<SurfaceHeadroom> headrooms = [with(constants.Length)];

        foreach (var (name, value) in constants)
        {
            if (name is nameof(Advertised))
                advertised = value;
            else if (IsHeadroom(name))
                headrooms.Add(new SurfaceHeadroom(ToolName(name.AsSpan(0, name.Length - Suffix.Length)), value));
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

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core;

internal static class ColdOutline
{
    internal static readonly AsyncLocal<TimeSpan?> BudgetOverride = new();

    private const string AssemblyName = "terse-cold-outline";

    private const string Note = "HEURISTIC parsed from syntax - the project's compilation was still realizing when the outline's wait ran out, so types are named as written; it keeps warming, and a later outline answers EXACT";

    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(10);

    internal static async Task<SemanticModel?> ModelAsync(LoadedWorkspace workspace, Document document, string ids, bool areFieldsShown, CancellationToken cancellationToken)
    {
        if (document.Project.TryGetCompilation(out _) || string.Equals(ids, "full", StringComparison.OrdinalIgnoreCase))
            return await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);

        if (await WrittenModelAsync(document, areFieldsShown, cancellationToken).ConfigureAwait(false) is { } written)
        {
            workspace.BeginRealizing(document.Project.Id);

            return written;
        }

        try
        {
            return await document.GetSemanticModelAsync(cancellationToken).WaitAsync(BudgetOverride.Value ?? Budget, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return await SyntaxModelAsync(document, cancellationToken).ConfigureAwait(false);
        }
    }

    internal static string Noted(SemanticModel model, string outline) =>
        model.Compilation.AssemblyName is AssemblyName ? outline + "\n" + Note : outline;

    private static async Task<SemanticModel?> SyntaxModelAsync(Document document, CancellationToken cancellationToken) =>
        await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false) is { } tree
            ? CSharpCompilation.Create(AssemblyName, [tree]).GetSemanticModel(tree)
            : null;

    internal static async Task<SemanticModel?> WrittenModelAsync(Document document, bool areFieldsShown, CancellationToken cancellationToken)
    {
        if (document.Project.CompilationOptions is not CSharpCompilationOptions options
            || ForeignGenerators.AreIn(document.Project)
            || await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false) is not { } tree
            || await GlobalAliases.OfAsync(document.Project, cancellationToken).ConfigureAwait(false) is not { } shared)
        {
            return null;
        }

        var root = await tree.GetRootAsync(cancellationToken).ConfigureAwait(false);
        var model = CSharpCompilation.Create(WrittenAssemblyName, [tree], document.Project.MetadataReferences, options).GetSemanticModel(tree);
        HashSet<string> aliases = [with(StringComparer.Ordinal), .. shared, .. GlobalAliases.Declared(root)];

        var interfaces = await KnownInterfaces.BesideAsync(document, root, cancellationToken).ConfigureAwait(false);

        return new WrittenSignatures(model, aliases, interfaces, areFieldsShown).AreExact(root) ? model : null;
    }

    private const string WrittenAssemblyName = "terse-written-outline";
}

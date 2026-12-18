using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core;

internal static class ColdOutline
{
    internal static readonly AsyncLocal<TimeSpan?> BudgetOverride = new();

    private const string AssemblyName = "terse-cold-outline";

    private const string Note = "HEURISTIC parsed from syntax - the project's compilation was still realizing when the outline's wait ran out, so types are named as written; it keeps warming, and a later outline answers EXACT";

    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(10);

    internal static async Task<SemanticModel?> ModelAsync(Document document, string ids, CancellationToken cancellationToken)
    {
        var pending = document.GetSemanticModelAsync(cancellationToken);

        if (document.Project.TryGetCompilation(out _) || string.Equals(ids, "full", StringComparison.OrdinalIgnoreCase))
            return await pending.ConfigureAwait(false);

        try
        {
            return await pending.WaitAsync(BudgetOverride.Value ?? Budget, cancellationToken).ConfigureAwait(false);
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
}

using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class ExactName(WrittenNames written, NamedDocuments documents, params string[] names)
{
    private readonly WordSet wanted = documents.Table.Named(names);

    public async ValueTask<bool> IsInAsync(Project project, CancellationToken cancellationToken)
    {
        if (project.Language is not LanguageNames.CSharp)
            return true;

        foreach (var document in documents.Holding(project, wanted))
        {
            if (IsAmong((await written.OfAsync(document, cancellationToken).ConfigureAwait(false)).Ids))
                return true;
        }

        return false;
    }

    private bool IsAmong(int[] declared) => wanted.Meets(declared) || Array.Exists(declared, id => !wanted.Knows(id) && names.Contains(documents.Table[id], StringComparer.Ordinal));
}

using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class ExactName(WrittenNames written, SolutionWords words, string name)
{
    private readonly WordSet wanted = words.Table.Named(name);

    public async ValueTask<bool> IsInAsync(Project project, CancellationToken cancellationToken)
    {
        if (project.Language is not LanguageNames.CSharp)
            return true;

        foreach (var document in words.Holding(project.Id, wanted).Select(project.GetDocument).OfType<Document>())
        {
            if (IsAmong((await written.OfAsync(document, cancellationToken).ConfigureAwait(false)).Ids))
                return true;
        }

        return false;
    }

    private bool IsAmong(int[] names) => wanted.Meets(names) || (wanted.IsEmpty && Array.Exists(names, id => string.Equals(words.Table[id], name, StringComparison.Ordinal)));
}

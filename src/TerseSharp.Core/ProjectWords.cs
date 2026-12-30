using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class ProjectWords(DocumentId[] documents, FileWords[] files)
{
    private readonly int[] every = Joined(files);
    private readonly bool isOpaque = Array.Exists(files, static file => file.IsOpaque);

    public bool MayHold(WordSet wanted) => isOpaque || wanted.Meets(every);

    public DocumentId[] Holding(WordSet wanted) => MayHold(wanted) ? Selected(wanted, static (file, words) => file.MayHold(words)) : [];

    public DocumentId[] Selected<TWanted>(TWanted wanted, Func<FileWords, TWanted, bool> isWanted)
    {
        List<DocumentId> found = [];

        for (var index = 0; index < files.Length; index++)
        {
            if (isWanted(files[index], wanted))
                found.Add(documents[index]);
        }

        return [.. found];
    }

    public Dictionary<DocumentId, FileWords> ById() => documents.Zip(files).ToDictionary(static pair => pair.First, static pair => pair.Second);

    private static int[] Joined(FileWords[] files)
    {
        HashSet<int> every = [];

        foreach (var file in files)
            every.UnionWith(file.Ids);

        int[] ids = [.. every];
        Array.Sort(ids);

        return ids;
    }
}

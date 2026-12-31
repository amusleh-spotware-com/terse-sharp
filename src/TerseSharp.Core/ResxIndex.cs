namespace TerseSharp.Core;

public sealed class ResxIndex
{
    private static readonly string[] Extensions = [".resx", ".resw"];

    private readonly ParsedDocumentCache documents;
    private readonly ResxStore store;

    private ResxIndex(string root, ParsedDocumentCache documents, ResxStore store, IEnumerable<string> files)
    {
        Root = root;
        this.documents = documents;
        this.store = store;
        Families = Group(root, files);
    }

    public string Root { get; }

    public IReadOnlyList<ResxFamily> Families { get; }

    public static ResxIndex Of(string root, ParsedDocumentCache documents) =>
        Of(root, documents, new(), WorkspaceFiles.Enumerate(root, IsResource));

    internal static ResxIndex Of(string root, ParsedDocumentCache documents, ResxStore store, IEnumerable<string> files) =>
        new(root, documents, store, files);

    public static bool IsResource(string path) => IsResource(path.AsSpan());

    public static bool IsResource(ReadOnlySpan<char> path) =>
        WorkspaceFiles.Matches(Path.GetExtension(path), Extensions);

    public ResxFamily? FamilyOf(string fullPath) => Families.FirstOrDefault(family => family
        .Files
        .Any(file => string.Equals(file.Path, fullPath, StringComparison.OrdinalIgnoreCase)));

    public Result<ResxDocument> Read(string path) =>
        documents.Load(path, ParsedDocumentCache.ResourceFactor, Parse);

    public IReadOnlyList<ResxEntry> Entries(ResxFile file) => store.Entries.Of(file.Path).All;

    internal ResxEntries[] Entries(IEnumerable<ResxFile> files) => store.Entries.Of([.. files.Select(static file => file.Path)]);

    internal ResxDocument? Held(string path)
    {
        var proof = FileProof.Settled(path);

        if (!proof.IsProven || store.Entries.Of(path) is not { IsRead: true } entries)
            return null;

        var held = ResxDocument.Held(path, EncodedFile.Text(path), entries);

        return FileProof.Of(path) == proof ? held : null;
    }

    internal int Names(ResxEntries[] read) => store.Names(read);

    internal ResxFacts[] Facts(ResxFamily[] families) => store.Facts(families);

    public void Forget(string path)
    {
        documents.Forget(path);
        store.Entries.Forget(path);
    }

    private static Result<ResxDocument> Parse(string path)
    {
        string text;

        try
        {
            text = EncodedFile.Text(path);
        }
        catch (IOException exception)
        {
            return Result.Fail<ResxDocument>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"'{path}' could not be read: {exception.Message}"),
                "close whatever holds the file open and retry"));
        }

        return ResxDocument.Parse(path, text);
    }

    private ResxFamily[] Group(string root, IEnumerable<string> files)
    {
        Descriptor[][] groups =
        [
            .. files
                .Select(file => Describe(root, file))
                .GroupBy(static descriptor => descriptor.Key, StringComparer.OrdinalIgnoreCase)
                .Select(static group => group.OrderBy(static descriptor => descriptor.File.Culture ?? string.Empty, StringComparer.Ordinal).ToArray()),
        ];
        var neutral = Array.ConvertAll(groups, static group => Array.Find(group, static descriptor => descriptor.File.Culture is null) ?? group[0]);
        var read = Entries(neutral.Select(static descriptor => descriptor.File));

        return [.. groups.Select((group, at) => Family(group, neutral[at], read[at])).OrderBy(static family => family.Relative, StringComparer.Ordinal)];
    }

    private static ResxFamily Family(Descriptor[] group, Descriptor neutral, ResxEntries read)
    {
        ResxFile[] cultures = [.. group.Where(descriptor => descriptor != neutral).Select(static descriptor => descriptor.File)];

        return new ResxFamily(neutral.Name, neutral.File.Relative, neutral.File, cultures, Designer(neutral), KindOf(neutral, read));
    }

    private static string? Designer(Descriptor neutral)
    {
        var path = Path.Combine(neutral.Directory, neutral.Name + ".Designer.cs");

        return File.Exists(path) ? PositionFormat.Relative(neutral.Root, path) : null;
    }

    private static ResxKind KindOf(Descriptor neutral, ResxEntries read) => Path.GetExtension(neutral.File.Path) switch
    {
        var extension when string.Equals(extension, ".resw", StringComparison.OrdinalIgnoreCase) => ResxKind.Resw,
        _ => read.HasDesignerState ? ResxKind.WinForms : ResxKind.Localization,
    };

    private static Descriptor Describe(string root, string path)
    {
        var directory = Path.GetDirectoryName(path) ?? root;
        var stem = Path.GetFileNameWithoutExtension(path);
        var separator = stem.LastIndexOf('.');
        var candidate = separator < 0 ? null : stem[(separator + 1)..];
        var culture = candidate is not null && ResxCulture.IsCulture(candidate) ? candidate : null;
        var name = culture is null ? stem : stem[..separator];

        return new Descriptor(
            root,
            directory,
            name,
            new ResxFile(path, PositionFormat.Relative(root, path), culture),
            string.Create(CultureInfo.InvariantCulture, $"{directory}|{name}|{Path.GetExtension(path)}"));
    }

    private sealed record Descriptor(string Root, string Directory, string Name, ResxFile File, string Key);
}

namespace TerseSharp.Core;

public static class ResxService
{
    private const int ValueWidth = 80;

    public static Result<string> Files(LoadedWorkspace workspace, string? filter, int maxResults)
    {
        var index = workspace.Indexes.Resx();
        var projects = workspace.Indexes.ProjectFolders();
        var families = index.Families;
        var matched = filter is { Length: > 0 }
            ? families.Where(family => family.Relative.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToArray()
            : [.. families];

        var response = new ResponseBuilder("resx_files", "solution");

        response.Summary(ResultCap.Shown(matched.Length, maxResults), matched.Length, "families", "filter=");

        foreach (var facts in index.Facts([.. matched.Capped(maxResults)]))
            response.Line(Describe(facts, projects));

        return Result.Ok(response.ToString());
    }

    public static Result<string> Get(
        LoadedWorkspace workspace,
        string path,
        string cultures,
        string? prefix,
        string? key,
        bool values,
        int maxResults)
    {
        var located = ResxTarget.Locate(workspace, path);

        if (!located.IsOk)
            return Result.Fail<string>(located.Error!);

        var family = located.Value!.Family;
        var selected = Selected(family, cultures);

        return selected.Count is 0
            ? Result.Fail<string>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"no file in the family matches cultures='{cultures}'"),
                "pass neutral, all, or a comma-separated list of the cultures resx_files printed"))
            : Result.Ok(Rendered(located.Value!.Index, family, selected, new Selection(prefix, key, values), maxResults));
    }

    public static Result<string> Find(LoadedWorkspace workspace, string query, string scope, string? culture, int maxResults, bool chosen)
    {
        var index = workspace.Indexes.Resx();
        ResxFile[] files = [.. index.Families.SelectMany(static family => family.Files).Where(file => InCulture(file, culture))];
        var read = index.Entries(files);
        var hits = PathSweep.Parts(files.Length, at => Array.FindAll(read[at].All, entry => Matches(entry, query, scope)), CancellationToken.None);
        var total = hits.Sum(static found => found.Length);
        var shown = chosen ? ResultCap.Shown(total, maxResults) : ResultCap.Whole(total, maxResults);
        var response = new ResponseBuilder("resx_find", query).Chosen(chosen);

        response.Summary(shown, total, "entries", "culture=");

        foreach (var line in hits.SelectMany((found, at) => found.Select(entry => (File: files[at], Entry: entry))).Take(shown))
            response.Line(Hit(line.File, line.Entry, scope));

        return Result.Ok(response.ToString());
    }

    private static bool InCulture(ResxFile file, string? culture) => culture switch
    {
        null or "" => true,
        "neutral" => file.Culture is null,
        _ => string.Equals(file.Culture, culture, StringComparison.OrdinalIgnoreCase),
    };

    private static bool Matches(ResxEntry entry, string query, string scope) => scope switch
    {
        "value" => Contains(entry.Value, query),
        "comment" => Contains(entry.Comment, query),
        "all" => Contains(entry.Name, query) || Contains(entry.Value, query) || Contains(entry.Comment, query),
        _ => Contains(entry.Name, query),
    };

    private static bool Contains(string? text, string query) =>
        text is not null && text.Contains(query, StringComparison.OrdinalIgnoreCase);

    private static string Hit(ResxFile file, ResxEntry entry, string scope) => string.Create(
        CultureInfo.InvariantCulture,
        $"{file.Relative}#{entry.Name}:{entry.Line}  {ConfidenceTag.Of(Confidence.Exact)} {Field(entry, scope)}");

    private static string Field(ResxEntry entry, string scope) => scope switch
    {
        "comment" => string.Create(CultureInfo.InvariantCulture, $"comment=\"{Shorten(entry.Comment ?? string.Empty)}\""),
        _ => string.Create(CultureInfo.InvariantCulture, $"value=\"{Shorten(entry.Value)}\""),
    };

    private static string Rendered(
        ResxIndex index,
        ResxFamily family,
        IReadOnlyList<ResxFile> selected,
        Selection selection,
        int maxResults)
    {
        var keys = Keys(index, family, selection);
        var response = new ResponseBuilder("resx_get", family.Relative);

        response.Summary(ResultCap.Shown(keys.Count, maxResults), keys.Count, "keys", "prefix=");
        response.Note(Header(family, selected));

        string[] shown = [.. keys.Capped(maxResults)];
        var rows = Enumerable.Range(0, shown.Length).ToDictionary(row => shown[row], StringComparer.Ordinal);
        var columns = Array.ConvertAll(index.Entries(selection.Values ? selected : selected.Take(1)), read => Column(read, rows));

        for (var row = 0; row < shown.Length; row++)
            response.Line(Row(shown[row], selected, Array.ConvertAll(columns, column => column[row]), selection.Values));

        return response.ToString();
    }

    private static ResxEntry?[] Column(ResxEntries read, Dictionary<string, int> rows)
    {
        var column = new ResxEntry?[rows.Count];

        foreach (var entry in rows.Count is 0 ? [] : read.All)
        {
            if (rows.TryGetValue(entry.Name, out var row))
                column[row] ??= entry;
        }

        return column;
    }

    private static IReadOnlyList<string> Keys(ResxIndex index, ResxFamily family, Selection selection) =>
    [
        .. index
            .Entries(family.Neutral)
            .Select(entry => entry.Name)
            .Where(name => selection.Key is not { Length: > 0 } || string.Equals(name, selection.Key, StringComparison.Ordinal))
            .Where(name => selection.Prefix is not { Length: > 0 } || name.StartsWith(selection.Prefix, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal),
    ];

    private static string Header(ResxFamily family, IReadOnlyList<ResxFile> selected) => string.Create(
        CultureInfo.InvariantCulture,
        $"cultures={string.Join(",", selected.Select(file => file.Culture ?? "neutral"))}  designer={family.Designer ?? "-"}  kind={Kind(family)}");

    private static string Row(string name, IReadOnlyList<ResxFile> selected, ResxEntry?[] entries, bool values)
    {
        var tagged = string.Concat(name, "  ", Tag(entries[0]?.Kind ?? ResxEntryKind.Text));

        return values ? string.Concat(tagged, " ", string.Join("  ", entries.Select((entry, at) => Column(selected[at], entry)))) : tagged;
    }

    private static string Tag(ResxEntryKind kind) => kind switch
    {
        ResxEntryKind.Binary => "BINARY",
        ResxEntryKind.Typed => "TYPED",
        _ => ConfidenceTag.Of(Confidence.Exact),
    };

    private static string Column(ResxFile file, ResxEntry? entry) => entry is null
        ? string.Create(CultureInfo.InvariantCulture, $"{file.Culture ?? "neutral"}=MISSING")
        : string.Create(CultureInfo.InvariantCulture, $"{file.Culture ?? "neutral"}=\"{Shorten(entry.Value)}\"");

    private static IReadOnlyList<ResxFile> Selected(ResxFamily family, string cultures) => cultures switch
    {
        "all" => [.. family.Files],
        null or "" or "neutral" => [family.Neutral],
        _ => [.. family.Files.Where(file => cultures
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(wanted => string.Equals(file.Culture ?? "neutral", wanted, StringComparison.OrdinalIgnoreCase)))],
    };

    private static string Describe(ResxFacts facts, ProjectFolders projects)
    {
        var family = facts.Family;
        var cultures = family.Cultures.Count is 0
            ? "-"
            : string.Join(" ", family.Cultures.Zip(facts.CultureCounts, static (file, count) => string.Create(CultureInfo.InvariantCulture, $"{file.Culture}={count}")));

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{family.Relative}  {Kind(family)}  neutral={facts.NeutralCount}  {cultures}  missing={facts.Missing}  designer={family.Designer ?? "-"}  project={Project(family, projects)}");
    }

    private static string Kind(ResxFamily family) => family.Kind switch
    {
        ResxKind.WinForms => "winforms",
        ResxKind.Resw => "resw",
        _ => "localization",
    };

    private static string Shorten(string value)
    {
        var single = value.ReplaceLineEndings(" ");

        return single.Length <= ValueWidth ? single : single[..ValueWidth] + "...";
    }

    private static string Project(ResxFamily family, ProjectFolders projects) =>
        projects.Nearest(Path.GetDirectoryName(family.Neutral.Path)) is { } project
            ? Path.GetFileNameWithoutExtension(project)
            : "-";

    private readonly record struct Selection(string? Prefix, string? Key, bool Values);
}

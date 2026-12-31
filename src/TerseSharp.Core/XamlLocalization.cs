namespace TerseSharp.Core;

public readonly record struct ResourceEntry(string File, string Name, string Value);

public static class XamlLocalization
{
    public static Result<string> Render(LoadedWorkspace workspace, int maxResults)
    {
        var graph = workspace.Indexes.Xaml();
        var index = workspace.Indexes.Resx();
        ResxFile[] files = [.. index.Families.SelectMany(static family => family.Files)];
        var read = index.Entries(files);
        var uids = graph.Uids.ToArray();
        XamlUidSite[] shown = [.. uids.Capped(maxResults)];
        var entries = Entries(files, read, shown);
        var response = new ResponseBuilder("xaml_localization", "solution");

        response.Summary(ResultCap.Shown(uids.Length, maxResults), uids.Length, "x:Uid declarations", "maxResults=");
        response.Note(string.Create(
            CultureInfo.InvariantCulture,
            $"resourceFiles={files.Length} entries={index.Names(read)}"));

        foreach (var uid in shown)
            response.Line(Describe(uid, entries));

        return Result.Ok(response.ToString());
    }

    private static string Describe(XamlUidSite uid, ILookup<string, ResourceEntry> entries)
    {
        var matches = entries[uid.Uid].Concat(entries.Where(group => group.Key.StartsWith(uid.Uid + ".", StringComparison.Ordinal)).SelectMany(group => group)).ToArray();

        var resolution = matches.Length is 0
            ? "UNRESOLVED no .resx or .resw entry is named for this uid"
            : string.Create(CultureInfo.InvariantCulture, $"{matches.Length} entry(s): {string.Join(", ", matches.Take(4).Select(entry => entry.File + "#" + entry.Name))}");

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{uid.File}:{uid.Line}  {(matches.Length is 0 ? "HEURISTIC" : "EXACT")} {uid.TypeName}  uid={uid.Uid}  {resolution}");
    }

    private static ILookup<string, ResourceEntry> Entries(ResxFile[] files, ResxEntries[] read, XamlUidSite[] shown)
    {
        var wanted = shown.Select(static uid => uid.Uid).ToHashSet(StringComparer.Ordinal).GetAlternateLookup<ReadOnlySpan<char>>();

        return (shown is [] ? [] : files.SelectMany((file, at) => read[at].All.Where(entry => Names(wanted, entry.Name)).Select(entry => new ResourceEntry(file.Relative, entry.Name, entry.Value))))
            .ToLookup(static entry => entry.Name, StringComparer.Ordinal);
    }

    private static bool Names(HashSet<string>.AlternateLookup<ReadOnlySpan<char>> wanted, ReadOnlySpan<char> name)
    {
        if (wanted.Contains(name))
            return true;

        for (var end = name.LastIndexOf('.'); end >= 0; end = name[..end].LastIndexOf('.'))
        {
            if (wanted.Contains(name[..end]))
                return true;
        }

        return false;
    }
}

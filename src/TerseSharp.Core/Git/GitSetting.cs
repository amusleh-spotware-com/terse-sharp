namespace TerseSharp.Core.Git;

public readonly record struct GitSetting(string Origin, string Key, string Value)
{
    private const string FileOrigin = "file:";

    public string? File => Origin.StartsWith(FileOrigin, StringComparison.Ordinal) ? Origin[FileOrigin.Length..] : null;

    public static IReadOnlyList<GitSetting> Parse(string listed)
    {
        List<GitSetting> settings = [];
        var origin = string.Empty;
        var isOrigin = true;

        foreach (var range in listed.AsSpan().Split('\0'))
        {
            var part = listed.AsSpan(range);

            if (isOrigin)
                origin = new string(part);
            else
                settings.Add(Read(origin, part));

            isOrigin = !isOrigin;
        }

        return settings;
    }

    private static GitSetting Read(string origin, ReadOnlySpan<char> part)
    {
        var line = part.IndexOf('\n');

        return line < 0
            ? new(origin, new string(part), string.Empty)
            : new(origin, new string(part[..line]), new string(part[(line + 1)..]));
    }
}

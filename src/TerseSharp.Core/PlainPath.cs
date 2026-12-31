using System.Buffers;

namespace TerseSharp.Core;

internal static class PlainPath
{
    private const int DriveRoot = 3;
    private const int ShortestDevice = 3;
    private const int LongestPlainDevice = 4;

    private static readonly SearchValues<char> Rewritten = SearchValues.Create("/~\0");

    public static string Full(string path) => IsFull(path) ? path : Path.GetFullPath(path);

    public static bool IsFull(ReadOnlySpan<char> path) => OperatingSystem.IsWindows() ? IsFullOnWindows(path) : IsFullOnUnix(path);

    private static bool IsFullOnWindows(ReadOnlySpan<char> path) =>
        path is [var drive, ':', '\\', ..]
        && char.IsAsciiLetter(drive)
        && !path.ContainsAny(Rewritten)
        && !MayBeADevice(path)
        && AreWrittenOut(path[DriveRoot..], '\\');

    private static bool IsFullOnUnix(ReadOnlySpan<char> path) =>
        path is ['/', ..] && !path.Contains('\0') && AreSegments(path[1..], '/', static segment => segment is not ("." or ".."));

    private static bool AreWrittenOut(ReadOnlySpan<char> segments, char separator) =>
        AreSegments(segments, separator, static segment => segment is not [.., '.' or ' ']);

    private static bool AreSegments(ReadOnlySpan<char> segments, char separator, SegmentTest isKept)
    {
        var remaining = segments;

        while (!remaining.IsEmpty)
        {
            var end = remaining.IndexOf(separator);
            var segment = end < 0 ? remaining : remaining[..end];

            if (segment.IsEmpty || !isKept(segment))
                return false;

            remaining = end < 0 ? default : remaining[(end + 1)..];
        }

        return true;
    }

    private static bool MayBeADevice(ReadOnlySpan<char> path)
    {
        var name = path[(path.LastIndexOf('\\') + 1)..];
        var stem = name.IndexOfAny(".: ") is var end and >= 0 ? name[..end] : name;

        return stem.Length is >= ShortestDevice and <= LongestPlainDevice || stem is [.., '$'];
    }

    private delegate bool SegmentTest(ReadOnlySpan<char> segment);
}

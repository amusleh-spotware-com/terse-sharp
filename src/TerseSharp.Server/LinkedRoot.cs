using System.Text;

namespace TerseSharp.Server;

internal sealed record LinkedRoot(string Opened, string Real)
{
    private bool IsLinked => !Opened.Equals(Real, PathBoundary.Comparison);

    public static LinkedRoot From(string directory)
    {
        if (directory is not { Length: > 0 })
            return new LinkedRoot(directory, directory);

        var opened = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));

        return new LinkedRoot(opened, PathBoundary.RealDirectory(opened));
    }

    public string[] Followed(string[] arguments) => IsLinked
        ? Array.ConvertAll(arguments, argument => Swapped(argument, Opened, Real))
        : arguments;

    public ProcessRun Restored(ProcessRun run) => IsLinked
        ? run with
        {
            Output = Swapped(run.Output, Real, Opened),
            StandardOutput = Swapped(run.StandardOutput, Real, Opened),
            StandardError = Swapped(run.StandardError, Real, Opened),
        }
        : run;

    internal static string Swapped(string text, string from, string to)
    {
        var swapped = new StringBuilder(text.Length);
        var copied = 0;

        for (var at = text.IndexOf(from, PathBoundary.Comparison); at >= 0; at = text.IndexOf(from, at + from.Length, PathBoundary.Comparison))
        {
            if (!StartsAPath(text.AsSpan(0, at)) || !EndsAFolder(text.AsSpan(at + from.Length)))
                continue;

            swapped.Append(text, copied, at - copied).Append(to);
            copied = at + from.Length;
        }

        return copied is 0 ? text : swapped.Append(text, copied, text.Length - copied).ToString();
    }

    private static bool StartsAPath(ReadOnlySpan<char> before) => before is not [.., var last] || !IsPathCharacter(last);

    private static bool EndsAFolder(ReadOnlySpan<char> after) => after is [] or ['/' or '\\', ..];

    private static bool IsPathCharacter(char character) =>
        char.IsLetterOrDigit(character) || character is '/' or '\\' or '.' or '_' or '-';
}

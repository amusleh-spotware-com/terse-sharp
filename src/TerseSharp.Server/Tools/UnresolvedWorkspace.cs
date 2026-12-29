namespace TerseSharp.Server.Tools;

internal static class UnresolvedWorkspace
{
    private const string Held = "the payload is held, so the retry is the token plus workspace=<one of the solutions named above> and the flags this call carried (dryRun=, allowErrors=, allowPolicy=)";

    private static readonly string[] Refusals = ["ERROR WorkspaceNotFound:", "ERROR AmbiguousWorkspace:"];

    public static async Task<string> HeldAsync(Task<string> pending, EditTools.Carry carry, string? heldRoot = null)
    {
        var answer = await pending.ConfigureAwait(false);

        return heldRoot is null && carry.Tool is { Length: > 0 } tool && Holds(answer, carry)
            ? string.Concat(answer, "\n" + Held, "\nretryWith=", EditTools.Remember(tool, carry, string.Empty))
            : answer;
    }

    public static EditTools.Carry Writing(FileService.FileWrite[]? files, FileService.FileWrite single, bool overwrite, string[]? usings)
    {
        FileService.FileWrite[] sent = files is { Length: > 0 } ? files : [single];

        return new EditTools.Carry(
            "write_text",
            Array.ConvertAll(sent, file => file.Path),
            Array.ConvertAll(sent, file => file.Content),
            Usings: usings,
            Forced: Array.ConvertAll(sent, file => single.Force || file.Force),
            Overwrite: overwrite);
    }

    private static bool Holds(string answer, EditTools.Carry carry) =>
        EditTools.Worth(carry) && Array.Exists(Refusals, refusal => answer.StartsWith(refusal, StringComparison.Ordinal));
}

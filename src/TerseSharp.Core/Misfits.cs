namespace TerseSharp.Core;

internal static class Misfits
{
    public static TerseError Replaced(string token, string path, string earlier) => Errors.Invalid(
        $"{token} replaces {path} whole, and {earlier} already changes that file",
        $"send {token} first, because later tokens apply to the text the earlier ones make, or leave one of the two out");

    public static TerseError Uncounted(string token, string? path) => Errors.Invalid(
        $"{token} picks its match in {path} with an occurrence= counted before the other edits changed that file",
        "send that edit with an oldText that matches once, or land its token alone");

    public static TerseError Swallowed(string token, string path, PlannedFile earlier) => Errors.Invalid(
        $"{token} replaces lines of {path} that {earlier.Token} changes, so that change would be lost without a word",
        earlier.Write.Plan is { Base: null }
            ? $"leave {token} out and put the lines as they should read in edits= beside the tokens, which apply to the text {earlier.Token} holds"
            : $"send {token} before {earlier.Token}, because later tokens apply to the text the earlier ones make, or leave it out and put the text that holds both changes in edits= beside the tokens");

    public static TerseError Unapplied(string token, string path, IReadOnlyList<string> failed) => Errors.Invalid(
        $"nothing was written, because {token} does not apply to '{path}': {string.Join("; ", failed)}",
        token is HeldPlan.Passed
            ? "correct that entry: edits= apply to the text the tokens make, not to the file on disk"
            : $"correct {token} alone with dryRun=true, which prints a new token, and send the list with that one in its place");
}

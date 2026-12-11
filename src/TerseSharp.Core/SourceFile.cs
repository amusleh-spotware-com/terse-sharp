namespace TerseSharp.Core;

public static class SourceFile
{
    public static Result<string>? Reject(string path, string full, bool force) =>
        force || !IsCSharp(path)
            ? null
            : Refused(string.Create(CultureInfo.InvariantCulture, $"'{path}' is a C# file"), Remedy(full));

    public static Result<string>? Reject(LoadedWorkspace workspace, string path, string full, bool force) =>
        force || !IsCSharp(path) || Admitted(workspace, path, full)
            ? null
            : File.Exists(full)
                ? Refused(string.Create(CultureInfo.InvariantCulture, $"'{path}' is a C# file no loaded project compiles"), UncompiledRemedy)
                : Reject(path, full, force: false);

    private static string Remedy(string full) => File.Exists(full)
        ? "use replace_symbol_body, replace_symbol, add_member or rename_symbol so the edit is compile-gated, or pass force=true"
        : "no loaded project compiles this path, so no symbol tool can address it: create it with write_text force=true as plain text - nothing compiles it - or under a project's own directory, where a new .cs file is compile-gated and needs no force";

    public static bool IsCSharp(ReadOnlySpan<char> path) =>
        Path.GetExtension(path).Equals(".cs", StringComparison.OrdinalIgnoreCase);

    private const string UncompiledRemedy = "no symbol tool can address a file no loaded project compiles: pass force=true to edit it as plain text - nothing compiles it, so the compile gate is skipped, but the .terse.json policy still refuses what it rejects - or load_workspace the solution whose project compiles it and edit it there with replace_symbol_body, replace_symbol or add_member";

    private static Result<string> Refused(string message, string remedy) => Result.Fail<string>(Errors.Invalid(message, remedy));

    public static bool Creatable(LoadedWorkspace workspace, string full) =>
        !File.Exists(full) && FileService.CompilingProject(workspace, full) is not null;

    private static bool Admitted(LoadedWorkspace workspace, string path, string full) =>
        DocumentLookup.Find(workspace, path) is not null || Creatable(workspace, full);
}

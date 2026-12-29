namespace TerseSharp.Core;

public readonly record struct Result<TValue>(TValue? Value, TerseError? Error)
{
    public bool IsOk => Error is null;
}

public static class Result
{
    public static Result<TValue> Ok<TValue>(TValue value) => new(value, null);

    public static Result<TValue> Fail<TValue>(TerseError error) => new(default, error);
}

public static class Errors
{
    public static TerseError NotLoaded() => new(
        TerseErrorCode.WorkspaceNotLoaded,
        "no workspace is loaded",
        "call load_workspace(path) or start the server inside a solution directory");

    public static TerseError Suspended(string solution) => new(
        TerseErrorCode.WorkspaceNotLoaded,
        string.Create(CultureInfo.InvariantCulture, $"{solution} is unloaded while a build or test run releases its MSBuild file locks, and it reloads when that run ends - its undo history is carried over"),
        "retry this same call once that run has answered (run_tests status=<id> waitSeconds=N for a detached run); do NOT call load_workspace, which races the run that unloaded it");

    public static TerseError WorkspaceNotFound(string hint, IReadOnlyList<string> loaded, IReadOnlyList<string> unloaded) => new(
        TerseErrorCode.WorkspaceNotFound,
        string.Create(CultureInfo.InvariantCulture, $"no loaded workspace matches '{hint}'"),
        unloaded.Count is 0
            ? "loaded: " + string.Join(", ", loaded)
            : UnloadedSolutions(unloaded) + "; loaded: " + string.Join(", ", loaded));

    public static TerseError AmbiguousWorkspace(IReadOnlyList<string> loaded) => new(
        TerseErrorCode.AmbiguousWorkspace,
        "several workspaces are loaded and the request does not identify one",
        "pass workspace=<solution file name, worktree name or full path>; loaded: " + string.Join(" | ", loaded));

    public static TerseError SymbolNotFound(string symbolId, IReadOnlyList<string> nearest) => new(
            TerseErrorCode.SymbolNotFound,
            string.Create(CultureInfo.InvariantCulture, $"symbol '{symbolId}' did not resolve"),
            nearest.Count is 0
                ? SearchForTheId
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $"nearest (showing {Math.Min(nearest.Count, MaxListedCandidates)} of {nearest.Count}): {string.Join(", ", nearest.Take(MaxListedCandidates))}"));

    public static TerseError AmbiguousSymbol(string symbolId, IReadOnlyList<string> candidates) => new(
        TerseErrorCode.AmbiguousSymbol,
        string.Create(CultureInfo.InvariantCulture, $"symbol '{symbolId}' resolves in {candidates.Count} places"),
        "pass workspace= to narrow it; candidates: " + string.Join(", ", candidates));

    public static TerseError AmbiguousName(string name, IReadOnlyList<string> candidates, int total) => new(
        TerseErrorCode.AmbiguousSymbol,
        string.Create(CultureInfo.InvariantCulture, $"name '{name}' resolves to {total} symbols"),
        string.Create(
            CultureInfo.InvariantCulture,
            $"pass one of these ids, or qualify the name with its containing type (showing {candidates.Count} of {total}): {string.Join(", ", candidates)}"));

    public static TerseError SaturatedName(string name, int cap) => new(
        TerseErrorCode.AmbiguousSymbol,
        string.Create(CultureInfo.InvariantCulture, $"name '{name}' matches more than {cap} symbols, so it cannot be resolved safely"),
        Qualifying(name));

    public static TerseError DocumentNotFound(string path) => new(
        TerseErrorCode.DocumentNotFound,
        string.Create(CultureInfo.InvariantCulture, $"'{path}' is not a document in the loaded workspace"),
        "check the path, or run find_files on it - a concrete path answers ABSENT, EXCLUDED or EXISTS, so a missing file and an excluded one are told apart without a shell");

    public static TerseError OutOfWorkspace(string path) => new(
        TerseErrorCode.OutOfWorkspace,
        string.Create(CultureInfo.InvariantCulture, $"'{path}' resolves outside the workspace root"),
        "pass a path inside the loaded workspace");

    public static TerseError ProjectOutOfWorkspace(string project) => new(
            TerseErrorCode.OutOfWorkspace,
            string.Create(CultureInfo.InvariantCulture, $"'{project}' resolves outside the workspace root"),
            string.Create(CultureInfo.InvariantCulture, $"load_workspace path={project} loads it; then pass workspace={Path.GetFileNameWithoutExtension(project)} to build, run_tests, list_tests or clean"));

    public static TerseError CompileRegression(
                IReadOnlyList<string> diagnostics,
                RollbackHints hints = default,
                string? tool = null) => new(
                TerseErrorCode.CompileRegression,
                "the edit introduced compile errors and was rolled back:\n" + string.Join("\n", diagnostics),
                Rollback(diagnostics, hints, tool));

    private static string Unhinted(string? tool) => HoldsUsings(tool)
        ? "fix the edit, or send the members that broke with it as one replace_symbol symbolIds/declarations batch"
        : "fix the edit in the content you send";

    private static string Override(string? tool) => tool is "write_text" or "edit_text"
        ? ", or pass allowErrors=true beside the retryWith token below to apply the held text without re-sending it"
        : ", or pass allowErrors=true to land it before the member it names";

    private static string Rollback(IReadOnlyList<string> diagnostics, RollbackHints hints, string? tool) => hints switch
    {
        { Collisions: { Count: > 0 } collisions } => Ambiguity(collisions, tool),
        { Imports: { Count: > 0 } imports } => Missing(imports, tool),
        { Callers: { Count: > 0 } callers } => Broken(callers, tool),
        { Implementers: { Count: > 0 } implementers } => Unimplemented(implementers, tool),
        { Fields: { Count: > 0 } fields } => Unassigned(fields, tool),
        { Undeclared: { Count: > 0 } members } => UndeclaredMembers.Remedy(members, tool),
        _ when UnwrittenNames.TypeRemedy(diagnostics, tool) is { } types => types,
        _ => UndeclaredMembers.AnyIn(diagnostics) ? Unhinted(tool) + Override(tool) : Unhinted(tool),
    };

    internal static string CallerBatch(IReadOnlyList<string> callers) =>
        "send these callers in the same replace_symbol symbolIds/declarations batch: " + string.Join(", ", callers);

    public static TerseError EditConflict(string message) => new(
        TerseErrorCode.EditConflict,
        message,
        "re-read the target and retry");

    public static TerseError Overtaken(string[] paths) => new(
        TerseErrorCode.EditConflict,
        string.Create(CultureInfo.InvariantCulture, $"{string.Join(", ", paths)} changed after this call read it - another edit or an external write landed first, and nothing was written, so that change is kept"),
        "re-run this call so it reads the current text; edits of one file issued in parallel must be sent one after the other");

    public static TerseError Invalid(string message, string remedy) =>
        new(TerseErrorCode.InvalidArgument, message, remedy);

    public static TerseError Cancelled() => new(
        TerseErrorCode.Cancelled,
        "the call was cancelled before it produced a result",
        "retry, or narrow the request with a path or maxResults");

    public static TerseError Blank(string name, params string[] aliases) => new(
    TerseErrorCode.InvalidArgument,
    string.Create(CultureInfo.InvariantCulture, $"'{name}' is required and cannot be empty"),
    aliases.Length is 0
        ? string.Create(CultureInfo.InvariantCulture, $"pass a non-empty {name}")
        : string.Create(CultureInfo.InvariantCulture, $"pass a non-empty {name}, spelled {name} or {string.Join(" or ", aliases)}"));

    public static TerseError ProjectNotFound(string project, IReadOnlyList<string> known) => new(
        TerseErrorCode.ProjectNotFound,
        string.Create(CultureInfo.InvariantCulture, $"'{project}' is neither a path under the workspace root nor a project of the solution"),
        known.Count is 0
            ? "pass the path to a .csproj, or call list_projects to see the solution's projects"
            : "pass a project name or a .csproj path; closest: " + string.Join(", ", known));

    public static TerseError AmbiguousProject(string project, IReadOnlyList<string> paths) => new(
        TerseErrorCode.AmbiguousProject,
        string.Create(CultureInfo.InvariantCulture, $"project name '{project}' matches {paths.Count} projects"),
        string.Create(
            CultureInfo.InvariantCulture,
            $"pass the full path instead (showing {Math.Min(paths.Count, MaxListedProjects)} of {paths.Count}): {string.Join(", ", paths.Take(MaxListedProjects))}"));

    private const int MaxListedProjects = 8;
    private const int MaxListedCandidates = 5;

    public static TerseError Internal(Exception exception) => new(
        TerseErrorCode.Internal,
        string.Create(CultureInfo.InvariantCulture, $"{exception.GetType().Name}: {exception.Message}"),
        "this is a server defect, not a bad call - the arguments were accepted and the failure happened afterwards; report it at https://github.com/amusleh-spotware-com/terse-sharp/issues, and retry only if the message names a transient cause such as a locked file");

    public static TerseError DocumentNotFound(string path, string remedy) => new(
        TerseErrorCode.DocumentNotFound,
        string.Create(CultureInfo.InvariantCulture, $"'{path}' is not a document in the loaded workspace"),
        remedy);

    public static TerseError OutsideLoadedSolution(string path, SiblingOwner owner, string loadedPath) => new(
        TerseErrorCode.DocumentNotFound,
        string.Create(CultureInfo.InvariantCulture, $"'{path}' exists on disk but is not a document of the loaded {Path.GetFileName(loadedPath)}: it belongs to {owner.Project}, which {Path.GetFileName(owner.SolutionPath)} beside it holds"),
        string.Create(CultureInfo.InvariantCulture, $"load_workspace path={Path.GetFileName(owner.SolutionPath)} replace=true serves it, or keep both loaded and pass workspace= on every call"));

    internal static string QuotedList(IReadOnlyList<string> names) =>
            string.Join(", ", names.Select(name => "\"" + name + "\""));

    public static TerseError NoSuchMember(string symbolId, string type, IReadOnlyList<string> members) => new(
        TerseErrorCode.SymbolNotFound,
        string.Create(CultureInfo.InvariantCulture, $"'{symbolId}' did not resolve: type '{type}' declares no such member"),
        members.Count is 0
            ? string.Create(CultureInfo.InvariantCulture, $"'{type}' declares no member addressable by name; use get_type_outline symbolId={type} ids=full")
            : string.Create(
                CultureInfo.InvariantCulture,
                $"members of '{type}' ({Math.Min(members.Count, MaxListedCandidates)} of {members.Count}, nearest first): {string.Join(", ", members.Take(MaxListedCandidates))}"));

    public static TerseError Transient(Exception exception) => new(
        TerseErrorCode.Transient,
        string.Create(CultureInfo.InvariantCulture, $"{exception.GetType().Name}: {exception.Message}"),
        "MSBuild's out-of-process build host dropped the call; the project file was restored, and a file the edit was adding may already be on disk. Retry the same call - and send interdependent new files as one write_text files=[...] batch, which needs only one evaluation");

    public static TerseError TransientLanded(Exception exception, IReadOnlyList<string> landed, IReadOnlyList<string> missing) => new(
        TerseErrorCode.Transient,
        string.Create(CultureInfo.InvariantCulture, $"{exception.GetType().Name}: {exception.Message}  landed={string.Join(',', landed)}  {LandedVerdict(missing)}"),
        missing is []
            ? string.Create(CultureInfo.InvariantCulture, $"MSBuild's out-of-process build host dropped the call after the write reached disk with the requested content, so the same call again answers 0 files changed and reports no diagnostics. Do not retry - call {AnalyzeCall(landed)} for the diagnostics this call could not report")
            : string.Create(CultureInfo.InvariantCulture, $"MSBuild's out-of-process build host dropped the call after only some files reached disk. Retry with only the files not landed, then call {AnalyzeCall(landed)} for the diagnostics of the ones that did"));

    private static string LandedVerdict(IReadOnlyList<string> missing) =>
        missing is [] ? "retry would be a no-op" : string.Create(CultureInfo.InvariantCulture, $"not landed={string.Join(',', missing)}");

    private static string AnalyzeCall(IReadOnlyList<string> paths) =>
        paths is [var single]
            ? string.Create(CultureInfo.InvariantCulture, $"analyze path={single}")
            : string.Create(CultureInfo.InvariantCulture, $"analyze paths=[\"{string.Join("\",\"", paths)}\"]");

    private static string Queued(TimeSpan queued) => queued <= TimeSpan.Zero
        ? string.Empty
        : string.Create(CultureInfo.InvariantCulture, $", and it was still running after this call queued behind it for its whole {queued.TotalSeconds:F0}s timeoutSeconds");

    public static TerseError RunInFlight(string tool, ActiveRun holder, TimeSpan queued = default) => new(
        TerseErrorCode.RunInFlight,
        string.Create(
            CultureInfo.InvariantCulture,
            $"{holder.Tool} is already running for this solution in this process, started {ActiveRuns.Age(holder).TotalSeconds:F1}s ago{Detailed(holder.Detail)}{Queued(queued)}, so {tool} would build into its file locks"),
        "a build or test call queues behind that run for up to its own timeoutSeconds, so a larger timeoutSeconds waits longer; or read that run's answer rather than starting a second one - this process started it, so the second can only fail on MSB3027 over the output the first is writing; a detach=true run answers run_tests status=\"<id>\", and run_tests status=\"cancel\" kills a run whose caller stopped waiting and frees the solution; a run over a DIFFERENT solution is unaffected");

    private static string Detailed(string detail) => detail.Length is 0 ? string.Empty : " with " + detail;

    public static TerseError? MissingSdk(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains(SdkNotFoundHeadline, StringComparison.Ordinal))
                return SdkNotFound(SdkField(current.Message, "Requested SDK version:"), SdkField(current.Message, "global.json file:"), InstalledSdks(current.Message));
        }

        return null;
    }

    public static TerseError SdkNotFound(string requested, string globalJson, string installed) => new(
        TerseErrorCode.SdkNotFound,
        string.Create(CultureInfo.InvariantCulture, $"global.json pins .NET SDK {requested} and no installed SDK satisfies it  globalJson={globalJson}  installed={installed}"),
        string.Create(CultureInfo.InvariantCulture, $"a retry cannot succeed while the installed SDKs stay the same - install .NET SDK {requested} (https://aka.ms/dotnet/download) or relax the pin in {globalJson} to an installed version, then load_workspace again; a file the edit was adding may already be on disk"));

    private const string SdkNotFoundHeadline = "A compatible .NET SDK was not found";

    private const string InstalledSdksLabel = "Installed SDKs:";

    private static string SdkField(ReadOnlySpan<char> message, ReadOnlySpan<char> label)
    {
        var start = message.IndexOf(label, StringComparison.Ordinal);

        if (start < 0)
            return "unknown";

        var rest = message[(start + label.Length)..];
        var end = rest.IndexOfAny('\r', '\n');
        var value = (end < 0 ? rest : rest[..end]).Trim();

        return value.IsEmpty ? "unknown" : value.ToString();
    }

    private static string InstalledSdks(ReadOnlySpan<char> message)
    {
        var start = message.IndexOf(InstalledSdksLabel, StringComparison.Ordinal);
        var versions = start < 0 ? [] : SdkVersions(message[(start + InstalledSdksLabel.Length)..]);

        return versions is [] ? "unknown" : string.Join(',', versions);
    }

    private static List<string> SdkVersions(ReadOnlySpan<char> listing)
    {
        List<string> versions = [];

        foreach (var line in listing.EnumerateLines())
        {
            var entry = line.Trim();

            if (entry.IsEmpty && versions is [])
                continue;

            if (entry.IsEmpty || !char.IsAsciiDigit(entry[0]))
                break;

            var space = entry.IndexOf(' ');
            versions.Add((space < 0 ? entry : entry[..space]).ToString());
        }

        return versions;
    }

    public static bool IsBuildHostFailure(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current.GetType().Name is "RemoteInvocationException" or "ConnectionLostException" or "RemoteRpcException")
                return true;
        }

        return false;
    }

    public static TerseError UnsupportedRunner(string tool, string reason, string remedy) => new(
        TerseErrorCode.UnsupportedRunner,
        string.Create(CultureInfo.InvariantCulture, $"{tool} cannot answer under the Microsoft.Testing.Platform runner: {reason}"),
        remedy);

    public static TerseError OutsideWrite(string path) => new(
        TerseErrorCode.OutOfWorkspace,
        string.Create(CultureInfo.InvariantCulture, $"'{path}' resolves outside every loaded workspace root"),
        "pass force=true to write there deliberately - such a write is not compile-gated, because no project of this workspace compiles it - or pass a path inside the workspace");

    public static TerseError NameTaken(string signature, string type, int line) => new(
        TerseErrorCode.NameTaken,
        string.Create(CultureInfo.InvariantCulture, $"'{type}' already declares '{signature}', at line {line}"),
        "edit that member with replace_symbol or replace_symbol_body, or give the new one a parameter list no existing overload has - a duplicate name is decidable from syntax, so nothing was compiled and nothing was written");

    public static TerseError NoBody(string symbolId, string kind) => new(
        TerseErrorCode.InvalidArgument,
        string.Create(CultureInfo.InvariantCulture, $"replace_symbol_body cannot address '{symbolId}': it is a {kind}, and this tool edits a method, constructor, accessor or local function"),
        "use replace_symbol to replace the whole declaration, or edit_text force=true to change a field or property initializer");

    public static TerseError Misnamed(string declared, string addressed) => new(
            TerseErrorCode.InvalidArgument,
            string.Create(CultureInfo.InvariantCulture, $"declares '{declared}', but the paired symbolId addresses '{addressed}'"),
            "symbolIds and declarations are paired positionally - reorder the declarations to match, or send them one per call; pass rename=true to apply the differently-named declaration as written, or rename_symbol to rewrite the name and its references first; the mismatch is decidable from syntax, so nothing was compiled and nothing was written");

    public const string SearchForTheId = "use search_symbols to find the id";

    public static TerseError PolicyViolation(PolicyVerdict verdict) => new(
            TerseErrorCode.PolicyViolation,
            string.Create(
                CultureInfo.InvariantCulture,
                $"the edit introduced {verdict.Rejected.Length} policy violation(s) and was rolled back:\n{Violations(verdict)}"),
            verdict.Refused
                ? "fix the code above - this project's .terse.json sets policy.allowOverride=false, so allowPolicy=true is refused here"
                : "fix the code above, or pass allowPolicy=true to apply it anyway; the response then names every rule it bypassed")
    {
        Violations = verdict.Rejected,
    };

    private static string Violations(PolicyVerdict verdict) =>
        string.Join('\n', PolicyReport.Explained(verdict.Rejected));

    internal static bool HoldsUsings(string? tool) =>
        tool is null or "replace_symbol" or "replace_symbol_body" or "add_member";

    internal static string Missing(IReadOnlyList<string> imports, string? tool) => tool switch
    {
        _ when HoldsUsings(tool) || tool is "edit_text" => "retry with usings=[" + QuotedList(imports) + "] and the retryWith token below, which lands the import in the same compile-gated edit, or pass allowErrors=true to apply it anyway",
        "write_text" => "retry with usings=[" + QuotedList(imports) + "], force=true and the retryWith token below, which adds the import to the content the token holds - in a files= batch only to the .cs files that use it - and lands it in the same compile-gated edit, or pass allowErrors=true to apply it anyway",
        _ => tool + " declares no usings= and no retryWith=, so put " + QuotedList(imports) + " in the file's own using directives in the content you send, or pass allowErrors=true to apply it anyway",
    };

    internal static string Ambiguity(IReadOnlyList<string> collisions, string? tool) => HoldsUsings(tool)
        ? "the ambiguity was introduced by usings=[" + QuotedList(collisions) + "] which this edit added - retry with usings=[] and the retryWith token below to drop it, fully qualify the name, or pass allowErrors=true to apply it anyway"
        : tool + " declares no usings=, so the ambiguity comes from the file's own using directives - fully qualify the name in the content you send, or pass allowErrors=true to apply it anyway";

    internal static string Broken(IReadOnlyList<string> callers, string? tool) => HoldsUsings(tool)
        ? CallerBatch(callers) + ", or pass allowErrors=true to apply it anyway"
        : tool + " cannot batch a symbol edit, so fix these callers in the content you send: " + string.Join(", ", callers) + ", or pass allowErrors=true to apply it anyway";

    private static string Qualifying(string name) => name.Contains('.', StringComparison.Ordinal)
        ? string.Create(CultureInfo.InvariantCulture, $"'{name}' is already qualified, so qualifying it further will not help: pass its documentation id - symbolId=\"T:{name}\" when it names a type, or take the id from search_symbols")
        : "qualify the name with its containing type, or pass the documentation id from search_symbols";

    internal static string Unimplemented(IReadOnlyList<string> implementers, string? tool) => Declared(implementers) + tool switch
    {
        null or "add_member" => " - land them all in ONE compile-gated edit: add_member typeSymbolIds=[\"<the type you are editing>\", " + QuotedList(implementers) + "] declarations=[...], one declaration per type in the same order",
        "replace_symbol" or "replace_symbol_body" => " - retry with allowErrors=true and the retryWith token below to land this declaration, then add_member typeSymbolIds=[" + QuotedList(implementers) + "] declarations=[...] to land every implementation in ONE edit",
        _ => " - add the member to each of those types in the same edit, or pass allowErrors=true to apply it anyway",
    };

    private static string Declared(IReadOnlyList<string> implementers) =>
            "the new member is declared in no implementation: " + string.Join(", ", implementers);

    internal static string Unassigned(IReadOnlyList<string> fields, string? tool) =>
            "the new field is never assigned: " + string.Join(", ", fields) + (HoldsUsings(tool)
                ? " - send it in the SAME edit as the member that writes it: replace_symbol symbolId=\"<that member>\" add=[\"<this field's declaration>\"], which lands both as one compile-gated edit, or pass allowErrors=true to apply it anyway"
                : " - add the member that writes it in the content you send, or pass allowErrors=true to apply it anyway");

    public static TerseError FileLocked(string path) => new(
            TerseErrorCode.FileLocked,
            string.Create(CultureInfo.InvariantCulture, $"'{path}' is held open by another process that shares no read access, so no read can open it"),
            "retry once that process closes it - no read_text argument helps, tail= included, because every read opens the file the same way; find_files stamps=true still answers its size and last-write time");

    public static TerseError WriteDenied(string path, bool readOnly) => readOnly
        ? new(
            TerseErrorCode.ReadOnly,
            string.Create(CultureInfo.InvariantCulture, $"'{path}' is read-only - the read-only attribute on Windows, no write permission for this user elsewhere - so no write replaces it"),
            "clear the mark only if the file is meant to be edited - attrib -r on Windows, chmod u+w elsewhere - then repeat the call; a read-only file is often deliberate (a source-control checkout, a generated or vendored file), and no argument of this call writes through it")
        : new(
            TerseErrorCode.FileLocked,
            string.Create(CultureInfo.InvariantCulture, $"'{path}' could not be replaced: access was denied on every retry - another process holds it open without delete sharing (an editor, an indexer, an antivirus scan), or this user may not write its directory"),
            "retry once that process closes it - no argument of this call helps, because every attempt replaces the file the same way; no holder is named, because only build's MSBuild output says who holds a file");

    private const int SharingViolationResult = unchecked((int)0x80070020);
    private const int LockViolationResult = unchecked((int)0x80070021);

    public static TerseError Timeout(string message, string remedy) =>
        new(TerseErrorCode.Timeout, message, remedy);

    public static TerseError Cancelled(string message, string remedy) => new(TerseErrorCode.Cancelled, message, remedy);

    public static TerseError Incomplete(string message, string remedy) => new(TerseErrorCode.Incomplete, message, remedy);

    public static TerseError RunNotFound(string id) => IsRunId(id)
        ? new(
            TerseErrorCode.RunNotFound,
            string.Create(CultureInfo.InvariantCulture, $"no detached run has id '{id}' in this server - ids live only as long as the process that answered them, so one a restarted server never issued cannot be found"),
            "start the run again - run_tests with the same arguments, or detach=true for a fresh id; no status= value can recover a run this process did not start")
        : new(
            TerseErrorCode.RunNotFound,
            string.Create(CultureInfo.InvariantCulture, $"'{id}' is not a terse-sharp run id - terse ids look like t1, and only run_tests detach=true issues one; a call your MCP client moved to the background reports through the client, not through status="),
            "wait for the client's own completion notification for that call; to poll a run from terse instead, start it with detach=true and pass the t<n> id it answers");

    public static bool IsSharingViolation(IOException exception) =>
        exception.HResult is SharingViolationResult or LockViolationResult;

    public static TerseError Locked(IOException exception) => new(
        TerseErrorCode.FileLocked,
        exception.Message,
        "retry once the other process closes the file - no argument of this call helps, because every attempt opens it the same way; find_files stamps=true still answers its size and last-write time");

    private static string UnloadedSolutions(IReadOnlyList<string> unloaded) => string.Create(
        CultureInfo.InvariantCulture,
        $"it is not loaded - {(unloaded.Count is 1 ? "load_workspace path=" + unloaded[0] : "load_workspace path= one of " + string.Join(", ", unloaded))} loads it; find_files, search_text, search_regex and changed_files answer it without a load with root={Path.GetDirectoryName(unloaded[0])}");

    private static bool IsRunId(ReadOnlySpan<char> id) => id is ['t', _, ..] && !id[1..].ContainsAnyExceptInRange('0', '9');

    public static TerseError WorkspaceNameTaken(string name, string holder) => new(
        TerseErrorCode.InvalidArgument,
        "workspace name '" + name + "' is already held by " + holder,
        "pass another name=, or unload_workspace " + Path.GetFileName(holder) + " first; nothing was loaded");
}

public readonly record struct RollbackHints(
    IReadOnlyList<string>? Imports = null,
    IReadOnlyList<string>? Callers = null,
    IReadOnlyList<string>? Collisions = null,
    IReadOnlyList<string>? Implementers = null,
    IReadOnlyList<string>? Fields = null,
    IReadOnlyList<string>? Undeclared = null);

using TerseSharp.Core;

namespace TerseSharp.Server;

internal readonly record struct GuardAim(string Target, string? Origin)
{
    private static readonly string[] Scoped = ["build", "run_tests", "list_tests", "clean", "package_list"];

    public bool Served => Inside || Tree is not null;

    private bool Named => (SolutionFile.IsSolutionFile(Target) || SolutionFile.IsProjectFile(Target)) && !Directory.Exists(Target);

    private string? Project => Named ? Target : ToolGuard.Marked(new DirectoryInfo(Target));

    private string? Home => ToolGuard.SolutionRoot(Origin);

    private string? Tree => ToolGuard.SolutionRoot(Named ? Path.GetDirectoryName(Target) : Target);

    private bool Inside => Home is { } home && PathBoundary.Contains(home, Target);

    public string Call(string call) => (Inside, call, Project) switch
    {
        (true, _, _) => call + Carried(call),
        (_, "clean", { } project) => call + Argument("path", project),
        _ => "load_workspace" + Argument("path", SolutionFile.IsSolutionFile(Target) ? Target : Tree ?? Target) + "  then  " + call + Carried(call),
    };

    private string Carried(string call)
    {
        if (!Scoped.Contains(call, StringComparer.Ordinal) || Project is not { } project)
            return string.Empty;

        if (!Inside || Home is not { } home)
            return Argument("project", project);

        return project.Equals(ToolGuard.Marked(new DirectoryInfo(home)), PathBoundary.Comparison)
            ? string.Empty
            : Argument("project", Path.GetRelativePath(home, project));
    }

    private static string Argument(string name, string path) => " " + name + "=\"" + path.Replace('\\', '/') + "\"";
}

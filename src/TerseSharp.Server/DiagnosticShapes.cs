namespace TerseSharp.Server;

internal static class DiagnosticShapes
{
    private const string ProjectFile = @"\.(?:\w*proj|slnx?|slnf)";

    private const string Coded = @"^.*?: (?:error|warning) [A-Za-z]+\d+:.*$";

    private const string Positioned = @"^.*?[^\s(]\(\d[\d,-]*\): error :.*$";

    private const string FromBuildFile = @"^(?:MSBUILD|.*?(?:" + ProjectFile + @"|\.props|\.targets)) : error :.*$";

    private const string InProject = @"^.*? : error :.*\[[^\]\r\n]+" + ProjectFile + @"(?:::[^\]\r\n]*)?\][ \t\r]*$";

    public const string Line = Coded + "|" + Positioned + "|" + FromBuildFile + "|" + InProject;
}

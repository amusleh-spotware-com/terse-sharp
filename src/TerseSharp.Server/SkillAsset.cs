using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace TerseSharp.Server;

public static class SkillAsset
{
    private const string Skill = "TerseSharp.Server.Assets.SKILL.md";
    private const string ReportSkill = "TerseSharp.Server.Assets.REPORT_SKILL.md";
    private const string PolicySkill = "TerseSharp.Server.Assets.POLICY_SKILL.md";

    public static string Read() => Resource(Skill);

    public static string ReadReport() => Resource(ReportSkill);

    public static string ReadPolicy() => Resource(PolicySkill);

    [SuppressMessage("ApiDesign", "RS0030:Do not use banned APIs", Justification = "An embedded manifest resource stream, not the file system: there is nothing to await.")]
    private static string Resource(string name)
    {
        using var stream = typeof(SkillAsset).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"embedded resource '{name}' is missing from {Assembly.GetExecutingAssembly().GetName().Name}");

        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }
}

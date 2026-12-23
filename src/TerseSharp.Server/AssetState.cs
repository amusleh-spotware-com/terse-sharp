namespace TerseSharp.Server;

public sealed record AssetState(bool SkillInstalled, bool SkillCurrent, bool GuardInstalled, bool GuardCurrent)
{
    public string? GuardSource { get; init; }

    public bool NeedsInstall =>
    !SkillInstalled || !SkillCurrent || !GuardInstalled || !GuardCurrent;
}

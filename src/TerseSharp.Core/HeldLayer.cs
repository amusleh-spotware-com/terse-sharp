namespace TerseSharp.Core;

public sealed record HeldLayer(IReadOnlyList<string>? Usings = null, bool Force = false, bool Overwrite = false)
{
    public bool IsPlain => this is { Usings: null, Force: false, Overwrite: false };

    public FileService.FileWrite Settled(FileService.FileWrite write) => write with
    {
        Force = write.Force || Force,
        Plan = write.Plan is { } plan ? plan with { Usings = Imports(plan), Overwrite = plan.Overwrite || Overwrite } : null,
    };

    private IReadOnlyList<string> Imports(PlannedOrigin plan) => Usings switch
    {
        null => plan.Usings,
        [] => [],
        var added => plan.Needing(added).Usings,
    };
}

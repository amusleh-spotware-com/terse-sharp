namespace Conditional.App;

public static class CrateRelease
{
    public static int Opened() => Crate.Open(7);
    public static string Label() => "Crate.Open";
}

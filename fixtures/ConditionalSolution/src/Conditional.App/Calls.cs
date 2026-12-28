namespace Conditional.App;

public static class Calls
{
    public static int Always() => Gate.Check(1);
#if !DEBUG
    public static int NotDebug() => Gate.Check(2) + Gate.Quiet(2);
#endif
}

namespace Conditional.Core;

public static class Split
{
#if NETSTANDARD2_0
    public static int Old(Engine engine) => engine.Turn(48);
#else
    public static int New(Engine engine) => engine.Turn(10);
#endif
    public static int Both(Engine engine) => engine.Turn(1) + engine.Turn(2);
}

namespace Conditional.App;

public static class VectorUses
{
#if !DEBUG
    public static int Indexed() => Vectors.Make()[1];
    public static void Scaled() => Vectors.Take(Vectors.Make() * Vectors.Make());
    public static void Created() => Vectors.Take(new(3));
#endif
}

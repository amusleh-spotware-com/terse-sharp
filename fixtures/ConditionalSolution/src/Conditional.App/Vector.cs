namespace Conditional.App;

public class Vector
{
    public Vector(int size) { }
    public int this[int index] => index;
    public static Vector operator *(Vector left, Vector right) => left;
    public static Vector operator -(Vector left, Vector right) => left;
}

public static class Vectors
{
    public static Vector Make() => new Vector(1);
    public static void Take(Vector vector) { }
}

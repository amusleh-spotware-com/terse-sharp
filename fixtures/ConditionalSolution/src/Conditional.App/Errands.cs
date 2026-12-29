namespace Conditional.App;

public static class Errands
{
    public static string Drive() => new Route().Slow(1);

    public static string Collect() => Depot.Load();

    public static string Haul() => new Route().Long(1);

    public static int Twice(int value) => value * 2;

    public static int Both() => Twice(1) + Twice(2);
}

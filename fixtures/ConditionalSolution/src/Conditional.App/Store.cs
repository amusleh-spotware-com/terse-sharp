namespace Conditional.App;

public class Store
{
    public static string Load() => "store";
}

public class Spare
{
    public static string Load() => "spare-load";

    public static string Fetch() => "spare-fetch";
}

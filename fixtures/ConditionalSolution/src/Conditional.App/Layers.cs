namespace Conditional.App;

public class Layer
{
    public string Old() => "base";
}

public class Upper : Layer
{
#if !DEBUG
    public new string Fresh() => "derived";
#endif
}

public static class Layers
{
    public static string Lower() => new Layer().Old();
#if !DEBUG
    public static string Higher() => new Upper().Old();
#endif
}

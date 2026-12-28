namespace Conditional.App;

public class Widget
{
    public Widget(int size) { }
    public Widget(string name) { }
}

public class Gadget : Widget
{
    public Gadget(int count) : base(count) { }
    public static Widget Named() => Widgets.Named();
}

public static class Widgets
{
    public static Widget Written() => new Widget(1);
    public static Widget Sized() => new(2);
    public static Widget Named() => new("c");
}

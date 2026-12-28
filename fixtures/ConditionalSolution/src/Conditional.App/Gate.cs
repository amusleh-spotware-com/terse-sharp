namespace Conditional.App;

public static class Gate
{
    public static int Check(int value) => value;
    public static int Quiet(int value) => value + 1;
}

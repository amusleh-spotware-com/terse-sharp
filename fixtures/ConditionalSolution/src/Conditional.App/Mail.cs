namespace Conditional.App;

public static class Mail
{
    public static int Send(int count) => count;
}

public static class Fake
{
    public static int Send(int count) => -count;
}

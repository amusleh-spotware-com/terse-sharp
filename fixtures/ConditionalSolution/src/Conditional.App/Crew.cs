namespace Conditional.App;

public class Crew
{
#if DEBUG
    public Crew() { }
#endif

    public static Crew Hire() => new Crew();
}

namespace TerseSharp.Server.Dashboard;

internal sealed class ShellMeter
{
    private static readonly AsyncLocal<ShellMeter?> Current = new();

    private readonly Lock gate = new();

    private TextSize printed;
    private bool failed;

    public TextSize? Shown
    {
        get
        {
            lock (gate)
                return printed.Characters is 0 ? null : BuiltInShell.Shown(printed, failed);
        }
    }

    public static ShellMeter Begin() => Current.Value = new();

    public static void Add(string output, bool broken)
    {
        if (Current.Value is { } meter)
            meter.Counted(BuiltInShell.Printed(output), broken);
    }

    public static void Forget() => Current.Value?.Emptied();

    private void Emptied()
    {
        lock (gate)
            (printed, failed) = (default, false);
    }

    private void Counted(TextSize size, bool broken)
    {
        lock (gate)
        {
            printed += size;
            failed |= broken;
        }
    }
}

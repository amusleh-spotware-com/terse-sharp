using System.Collections.Immutable;

namespace TerseSharp.Server.Dashboard;

internal sealed record ShellCommand(TextSize Printed, bool Failed)
{
    public static ShellCommand None { get; } = new(default, Failed: false);

    public TextSize Shown => BuiltInShell.Shown(Printed, Failed);

    public ShellCommand Plus(ShellCommand other) => new(Printed + other.Printed, Failed || other.Failed);
}

internal sealed class ShellMeter
{
    private static readonly AsyncLocal<ShellMeter?> Current = new();

    private readonly Lock gate = new();

    private ImmutableDictionary<string, ShellCommand> commands = [];

    public static ImmutableDictionary<string, ShellCommand>? Mark => Current.Value?.Read();

    public static ShellMeter Begin() => Current.Value = new();

    public static void Add(string output, bool broken, string target)
    {
        if (Current.Value is { } meter)
            meter.Counted(new(BuiltInShell.Printed(output), broken), target);
    }

    public static void Return(ImmutableDictionary<string, ShellCommand>? mark)
    {
        if (Current.Value is { } meter && mark is not null)
            meter.Reset(mark);
    }

    public TextSize? Shown(bool separately)
    {
        ShellCommand[] printed = [.. Read().Values];
        var whole = printed.Aggregate(ShellCommand.None, static (sum, one) => sum.Plus(one));

        return (whole.Printed.Characters, separately) switch
        {
            (0, _) => null,
            (_, true) => printed.Aggregate(default(TextSize), static (sum, one) => sum + one.Shown),
            _ => whole.Shown,
        };
    }

    private ImmutableDictionary<string, ShellCommand> Read()
    {
        lock (gate)
            return commands;
    }

    private void Reset(ImmutableDictionary<string, ShellCommand> mark)
    {
        lock (gate)
            commands = mark;
    }

    private void Counted(ShellCommand run, string target)
    {
        lock (gate)
            commands = commands.SetItem(target, commands.GetValueOrDefault(target, ShellCommand.None).Plus(run));
    }
}

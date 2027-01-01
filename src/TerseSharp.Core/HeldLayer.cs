namespace TerseSharp.Core;

public sealed record HeldLayer(IReadOnlyList<string>? Usings = null, bool Force = false, bool Overwrite = false)
{
    public bool IsPlain => this is { Usings: null, Force: false, Overwrite: false };

    public static HeldLayer Over(IReadOnlyList<RejectedEdit> held, HeldLayer sent)
    {
        HeldLayer[] layers = [.. held.Select(static token => token.Layer).OfType<HeldLayer>(), sent];

        return new(
            Array.FindLast(layers, static layer => layer.Usings is not null)?.Usings,
            Array.Exists(layers, static layer => layer.Force),
            Array.Exists(layers, static layer => layer.Overwrite));
    }
}

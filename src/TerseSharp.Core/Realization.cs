using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public enum CompilationDiscard
{
    Load,
    Idle,
    Pressure,
    Edit,
    External,
}

internal readonly record struct Realization(int Cached, int Realized, int Projects, CompilationDiscard Discard)
{
    public string Name => this switch
    {
        { Projects: 0 } => "none",
        _ when Cached == Projects => "cached",
        _ when Realized == Projects => "warm",
        { Discard: CompilationDiscard.Idle } => "idle",
        { Discard: CompilationDiscard.Pressure } => "pressure",
        { Discard: CompilationDiscard.Edit } => "invalidated",
        { Discard: CompilationDiscard.External } => "external",
        _ => "load",
    };
}

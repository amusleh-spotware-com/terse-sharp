namespace TerseSharp.Core;

public sealed record DeclaredBudget(int Advertised, IReadOnlyList<SurfaceHeadroom> Headrooms);

public readonly record struct SurfaceHeadroom(string Tool, int Tokens);

namespace TerseSharp.Core;

internal readonly record struct WalkedTree(IReadOnlyList<WorkspacePath> Files, bool HoldsLinks);

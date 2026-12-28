namespace TerseSharp.Core;

internal readonly record struct WorkspaceSeed(
    WorkspaceGenerations Generations,
    bool Watch,
    string? UndoNote,
    LoadAxes Axes = default,
    DateTimeOffset? ChangedSinceUtc = null,
    IReadOnlyList<LoadedWorkspace.HistoryEntry>? History = null)
{
    public static WorkspaceSeed Fresh(bool watch) => new(default, watch, null);

    public static WorkspaceSeed Fresh(bool watch, LoadAxes axes) => new(default, watch, null, axes);
}

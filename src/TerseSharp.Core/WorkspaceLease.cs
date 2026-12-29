namespace TerseSharp.Core;

public readonly record struct WorkspaceLease(LoadedWorkspace Workspace) : IDisposable
{
    public void Dispose() => Workspace.Release();

    public WorkspaceNote? Note { get; init; }
}

public readonly record struct WorkspaceNote(string Name, string Solution, string Text);

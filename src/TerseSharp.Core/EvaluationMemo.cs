using System.Collections.Concurrent;

namespace TerseSharp.Core;

internal readonly record struct DeclaredProperty(string Name, string Line);

internal sealed record EvaluatedProperties(DeclaredProperty[] Declared, EvaluationInputs Inputs);

internal sealed class EvaluationMemo(string root, WorkspaceSync sync)
{
    private const int MaxProjects = 64;

    private readonly ConcurrentDictionary<string, Held> held = new(PathBoundary.Comparer);

    private bool IsWatching => sync is { State: WatchState.Active, Reloading: false };

    public EvaluatedProperties Of(string projectPath, Func<string, EvaluatedProperties> evaluate)
    {
        var stirred = sync.Stirred;

        if (IsWatching && held.TryGetValue(projectPath, out var known) && known.Stirred == stirred && known.Properties.Inputs.AreSame())
            return known.Properties;

        var started = TimeProvider.System.GetUtcNow();
        var evaluated = evaluate(projectPath);

        if (held.Count >= MaxProjects)
            held.Clear();

        if (evaluated.Inputs.AreRead && evaluated.Inputs.AreSettled(root, started))
            held[projectPath] = new(evaluated, stirred);

        return evaluated;
    }

    private readonly record struct Held(EvaluatedProperties Properties, int Stirred);
}

namespace TerseSharp.Server.Git;

internal sealed record GitQuestion(string Root, IReadOnlyList<string> Arguments)
{
    private static readonly TreeTurn Treeless = new();
    private const char Separator = '\u0001';

    public string? Reference { get; init; }

    public IReadOnlyList<string> Paths { get; init; } = [];

    public bool ReadsIndex { get; init; }

    public bool ReadsTree { get; init; }

    public string? IdLines { get; init; }

    public LoadedWorkspace? Tree { get; init; }

    public string Key => string.Join(Separator, [Root, .. Arguments, string.Empty]);

    public Func<IReadOnlyList<string>?>? Narrowed { get; init; }

    public bool ListsTags { get; init; }

    public Task<GitRead> RunAsync(CancellationToken cancellationToken) => ListsTags
        ? GitTagReader.ReadAsync(this, cancellationToken)
        : GitRunner.ReadQueuedAsync(Root, Narrowed?.Invoke() ?? Arguments, cancellationToken);

    public TreeTurn? Turn() => (ReadsTree, Paths.All(IsPlain)) switch
    {
        (false, true) => Treeless,
        (true, true) when Paths.All(IsInside) => Tree?.Indexes.TreeTurn(),
        _ => null,
    };

    private static bool IsPlain(string path) => !path.StartsWith(':');

    private static bool IsInside(string path) => !Path.IsPathRooted(path) && !path.Contains("..", StringComparison.Ordinal);
}

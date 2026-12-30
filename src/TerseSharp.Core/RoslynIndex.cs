using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;

namespace TerseSharp.Core;

internal sealed class RoslynIndex(string name)
{
    private const string Reader = "GetRequiredIndexAsync";

    public static readonly RoslynIndex Bases = new("Microsoft.CodeAnalysis.FindSymbols.TopLevelSyntaxTreeIndex");
    public static readonly RoslynIndex Aliases = new("Microsoft.CodeAnalysis.FindSymbols.SyntaxTreeIndex");

    private readonly ConditionalWeakTable<Project, ProjectId> filled = [];
    private readonly Func<Document, CancellationToken, Task>? read = Found(name);

    public bool IsKnown => read is not null;

    public async Task FillAsync(IEnumerable<Project> projects, CancellationToken cancellationToken)
    {
        if (read is not { } reading)
            return;

        Project[] unread = [.. projects.Where(project => project.SupportsCompilation && !filled.TryGetValue(project, out _))];

        await Parallel.ForEachAsync(
            unread.SelectMany(static project => project.Documents),
            ParallelWork.Options(cancellationToken),
            async (document, token) => await reading(document, token).ConfigureAwait(false)).ConfigureAwait(false);

        foreach (var project in unread)
            filled.TryAdd(project, project.Id);
    }

    private static Func<Document, CancellationToken, Task>? Found(string name)
    {
        var index = typeof(SymbolFinder).Assembly.GetType(name);
        var reader = index?.GetMethod(Reader, BindingFlags.Public | BindingFlags.Static, [typeof(Document), typeof(CancellationToken)]);
        var typed = typeof(RoslynIndex).GetMethod(nameof(Typed), BindingFlags.NonPublic | BindingFlags.Static);

        return index is null || reader is null ? null : (Func<Document, CancellationToken, Task>?)typed?.MakeGenericMethod(index).Invoke(null, [reader]);
    }

    private static Func<Document, CancellationToken, Task> Typed<TIndex>(MethodInfo reader)
    {
        var read = reader.CreateDelegate<Func<Document, CancellationToken, ValueTask<TIndex>>>();

        return (document, token) => Started(read(document, token));
    }

    private static Task Started<TIndex>(ValueTask<TIndex> reading) => reading.IsCompletedSuccessfully ? Task.CompletedTask : reading.AsTask();
}

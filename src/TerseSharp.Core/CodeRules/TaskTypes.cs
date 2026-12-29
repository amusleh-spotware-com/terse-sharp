using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class TaskTypes
{
    public static bool IsTask(ITypeSymbol? type) => type is { Name: "Task" } && IsInTasks(type);

    public static bool IsWork(ITypeSymbol? type) => type is { Name: "Task" or "ValueTask" } && IsInTasks(type);

    public static bool IsStream(ITypeSymbol? type) => RuleGuards.IsNamed(type, "System.Collections.Generic.IAsyncEnumerable`1");

    public static bool IsToken(ITypeSymbol? type) => RuleGuards.IsNamed(type, "System.Threading.CancellationToken");

    public static bool IsSource(ITypeSymbol? type) => RuleGuards.IsNamed(type, "System.Threading.CancellationTokenSource");

    public static ITypeSymbol? ResultOf(ITypeSymbol? type) =>
        type is INamedTypeSymbol { TypeArguments: [var result] } && IsWork(type) ? result : null;

    public static bool IsInTasks(ITypeSymbol type) => type.ContainingNamespace is
    {
        Name: "Tasks",
        ContainingNamespace: { Name: "Threading", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } },
    };
}

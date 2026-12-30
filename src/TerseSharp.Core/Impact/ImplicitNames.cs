using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal static class ImplicitNames
{
    private static readonly FrozenSet<string> Bound = FrozenSet.Create(
        StringComparer.Ordinal,
        "GetEnumerator", "GetAsyncEnumerator", "MoveNext", "MoveNextAsync", "Current", "Dispose", "DisposeAsync",
        "GetAwaiter", "GetResult", "IsCompleted", "OnCompleted", "UnsafeOnCompleted", "Deconstruct", "Add", "Length", "Count", "Slice",
        "Invoke", "BeginInvoke", "EndInvoke", "Select", "SelectMany", "Where", "OrderBy", "OrderByDescending", "ThenBy", "ThenByDescending",
        "Join", "GroupJoin", "GroupBy", "Cast", "GetPinnableReference", "AppendLiteral", "AppendFormatted", "Equals", "GetHashCode", "PrintMembers",
        "SetResult", "SetException", "SetStateMachine", "Start", "AwaitOnCompleted", "AwaitUnsafeOnCompleted", "HasValue", "TryGetValue", "Value", "Finalize", "EnterScope");

    public static bool Holds(MemberDeclarationSyntax member, string name) =>
        Bound.Contains(name) || (name is "Create" or "Task" && WellKnown.IsBuilt(member)) || (member is MethodDeclarationSyntax method && BuildsCollection(method));

    public static bool IsLoop(string name) => name is "GetEnumerator" or "GetAsyncEnumerator";

    private static bool BuildsCollection(MethodDeclarationSyntax method) =>
        method.Modifiers.Any(SyntaxKind.StaticKeyword) && method.ParameterList.Parameters.Any(IsSpan);

    private static bool IsSpan(ParameterSyntax parameter) =>
        parameter.Type is { } type && type.DescendantTokens().Any(static token => token.ValueText is "ReadOnlySpan");
}

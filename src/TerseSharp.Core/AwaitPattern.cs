using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class AwaitPattern
{
    private const string Notification = "System.Runtime.CompilerServices.INotifyCompletion";

    public static bool Fits(SemanticModel model, int position, ITypeSymbol type) =>
        Parameterless(model.LookupSymbols(position, type, WellKnownMemberNames.GetAwaiter, includeReducedExtensionMethods: true)) is { ReturnType: var awaiter }
        && HasResult(model, position, awaiter)
        && Notifies(model.Compilation, awaiter);

    private static bool HasResult(SemanticModel model, int position, ITypeSymbol awaiter) =>
        model.LookupSymbols(position, awaiter, WellKnownMemberNames.IsCompleted) is [IPropertySymbol { Type.SpecialType: SpecialType.System_Boolean }]
        && Parameterless(model.LookupSymbols(position, awaiter, WellKnownMemberNames.GetResult)) is not null;

    private static bool Notifies(Compilation compilation, ITypeSymbol awaiter) =>
        compilation.GetTypeByMetadataName(Notification) is { } notification
        && awaiter.AllInterfaces.Contains(notification, SymbolEqualityComparer.Default);

    private static IMethodSymbol? Parameterless(ImmutableArray<ISymbol> members)
    {
        foreach (var member in members)
        {
            if (member is IMethodSymbol { Parameters.IsEmpty: true } method)
                return method;
        }

        return null;
    }
}

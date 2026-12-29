using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UndisposedTypes
{
    private const string TokenSource = "System.Threading.CancellationTokenSource";

    private static readonly FrozenSet<string> Harmless = FrozenSet.Create(
        StringComparer.Ordinal,
        "System.Threading.Tasks.Task",
        "System.Threading.Tasks.Task`1",
        "System.IO.MemoryStream",
        "System.IO.StringReader",
        "System.IO.StringWriter",
        "System.Net.Http.HttpClient",
        "System.Net.Http.HttpRequestMessage",
        "System.Net.Http.StringContent",
        "System.Net.Http.ByteArrayContent",
        "System.Net.Http.FormUrlEncodedContent",
        "System.Threading.Timer",
        "System.Timers.Timer",
        "System.Threading.PeriodicTimer",
        "System.Diagnostics.Metrics.Meter",
        "System.Diagnostics.ActivitySource",
        "System.Data.DataTable",
        "System.Data.DataSet",
        "System.Data.DataView",
        "System.ComponentModel.BackgroundWorker");

    private static readonly FrozenSet<string> StreamViews = FrozenSet.Create(
        StringComparer.Ordinal, "System.IO.StreamReader", "System.IO.StreamWriter", "System.IO.BinaryReader", "System.IO.BinaryWriter");

    private static readonly FrozenDictionary<string, string> NeededAfter = new Dictionary<string, string>
    {
        [TokenSource] = "CancelAfter",
        ["System.Threading.SemaphoreSlim"] = "AvailableWaitHandle",
        ["System.Threading.ManualResetEventSlim"] = "WaitHandle",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly string[] Files = ["System.IO.File", "System.IO.FileInfo"];

    private static readonly string[] Makers = [.. Files, "System.Security.Cryptography.HashAlgorithm", "System.Security.Cryptography.SymmetricAlgorithm", "System.Security.Cryptography.AsymmetricAlgorithm"];

    private static readonly string[] Scopes = ["Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions", "Microsoft.Extensions.DependencyInjection.IServiceScopeFactory"];

    private static readonly FrozenDictionary<string, string[]> Factories = new Dictionary<string, string[]>
    {
        ["Open"] = Files,
        ["OpenRead"] = Files,
        ["OpenWrite"] = Files,
        ["OpenText"] = Files,
        ["Create"] = Makers,
        ["CreateText"] = Files,
        ["AppendText"] = Files,
        ["Parse"] = ["System.Text.Json.JsonDocument"],
        ["OpenSubKey"] = ["Microsoft.Win32.RegistryKey"],
        ["CreateScope"] = Scopes,
        ["CreateAsyncScope"] = Scopes,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static bool MayCreate(ExpressionSyntax created) => created switch
    {
        BaseObjectCreationExpressionSyntax => true,
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } => Factories.ContainsKey(access.Name.Identifier.ValueText),
        InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax binding } => Factories.ContainsKey(binding.Name.Identifier.ValueText),
        _ => false,
    };

    public static bool Matters(ExpressionSyntax created, RuleContext context) => created switch
    {
        InvocationExpressionSyntax => IsFactory(context.SymbolOf(created) as IMethodSymbol),
        BaseObjectCreationExpressionSyntax made => context.TypeOf(made) is INamedTypeSymbol type && LifetimeOwners.IsDisposable(type) && HoldsResource(made, RuleGuards.FullName(type), context),
        _ => false,
    };

    private static bool IsFactory(IMethodSymbol? method) =>
        method is { ContainingType: { } type }
        && Factories.TryGetValue(method.Name, out var containers)
        && containers.Any(container => RuleGuards.IsOrDerivesFrom(type, container));

    private static bool HoldsResource(BaseObjectCreationExpressionSyntax made, string type, RuleContext context) =>
        !Harmless.Contains(type) && NeedsEnd(made, type) && !IsStandIn(made, type, context);

    private static bool IsStandIn(BaseObjectCreationExpressionSyntax made, string type, RuleContext context) =>
        HasForgivenNull(made) || IsView(made, type, context);

    private static bool HasForgivenNull(BaseObjectCreationExpressionSyntax made) =>
        made.ArgumentList?.Arguments.Any(static argument => argument.Expression.ToString() is "null!" or "default!") is true;

    private static bool NeedsEnd(BaseObjectCreationExpressionSyntax made, string type) =>
        !NeededAfter.TryGetValue(type, out var member)
        || HasDelay(made, type)
        || LifetimeScope.Named([LifetimeScope.Function(made) ?? made], member).Any();

    private static bool HasDelay(BaseObjectCreationExpressionSyntax made, string type) =>
        type is TokenSource && made.ArgumentList is { Arguments.Count: > 0 };

    private static bool IsView(BaseObjectCreationExpressionSyntax made, string type, RuleContext context) =>
        StreamViews.Contains(type) && made.ArgumentList?.Arguments.Any(argument => IsLentStream(argument.Expression, context)) is true;

    private static bool IsLentStream(ExpressionSyntax argument, RuleContext context) =>
        RuleGuards.IsOrDerivesFrom(context.TypeOf(argument), "System.IO.Stream") && !Matters(argument, context);
}

using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class HandlerParameters
{
    public static RuleHit? Fault(IPropertySymbol property) =>
        IsHandler(property.Name) && CallbackOf(property.Type) is { } callback && BlazorTypes.Has(property, BlazorTypes.Parameter)
            ? new("the parameter " + property.Name + " is a plain delegate, so the parent does not render again when it runs", "public " + callback + " " + property.Name + " { get; set; }") { Advisory = true }
            : null;

    private static bool IsHandler(string name) =>
        name is ['O', 'n', >= 'A' and <= 'Z', ..] || name.EndsWith("Changed", StringComparison.Ordinal) || name.EndsWith("Callback", StringComparison.Ordinal);

    private static string? CallbackOf(ITypeSymbol type) => type is INamedTypeSymbol { DelegateInvokeMethod: not null } called
        ? RuleGuards.FullName(called) switch
        {
            "System.Action" => "EventCallback",
            "System.Action`1" => Typed(called.TypeArguments[0]),
            "System.Func`1" when IsTask(called.TypeArguments[0]) => "EventCallback",
            "System.Func`2" when IsTask(called.TypeArguments[1]) => Typed(called.TypeArguments[0]),
            _ => null,
        }
        : null;

    private static bool IsTask(ITypeSymbol type) => RuleGuards.IsNamed(type, "System.Threading.Tasks.Task");

    private static string Typed(ITypeSymbol value) => "EventCallback<" + value.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + ">";
}

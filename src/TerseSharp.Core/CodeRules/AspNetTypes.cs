using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetTypes
{
    public const string HttpContext = "Microsoft.AspNetCore.Http.HttpContext";

    public const string HttpRequest = "Microsoft.AspNetCore.Http.HttpRequest";

    public const string HttpResponse = "Microsoft.AspNetCore.Http.HttpResponse";

    public const string RequestDelegate = "Microsoft.AspNetCore.Http.RequestDelegate";

    public const string ControllerBase = "Microsoft.AspNetCore.Mvc.ControllerBase";

    public const string HostedService = "Microsoft.Extensions.Hosting.IHostedService";

    public const string Builders = "Microsoft.AspNetCore.Builder";

    public const string Services = "Microsoft.Extensions.DependencyInjection";

    public static bool IsAny(ITypeSymbol? type, params ReadOnlySpan<string> names)
    {
        foreach (var name in names)
        {
            if (RuleGuards.IsOrDerivesFrom(type, name))
                return true;
        }

        return false;
    }

    public static bool IsResult(ITypeSymbol? type) =>
        IsAny(type, "Microsoft.AspNetCore.Http.IResult", "Microsoft.AspNetCore.Mvc.IActionResult");

    public static bool IsDeclaredIn(ISymbol? symbol, string space) =>
        string.Equals(symbol?.ContainingNamespace?.ToDisplayString(), space, StringComparison.Ordinal);
}

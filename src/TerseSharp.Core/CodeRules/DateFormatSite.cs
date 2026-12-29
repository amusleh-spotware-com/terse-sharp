using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record DateFormatSite(ExpressionSyntax? Value, string Format, ITypeSymbol Type)
{
    public bool FollowsCulture { get; init; }

    public bool IsHole { get; init; }

    public bool IsNullable { get; init; }

    public string Shown => Value is null ? "the date" : RuleGuards.Shown(Value);

    public string Rendered(string conversion)
    {
        var value = Value is null ? "" : DateNumbers.Term(Value);
        var access = IsNullable ? "?" : "";
        var call = $"{value}{access}{conversion}.ToString({DateFormat.Quoted(DateFormatRepair.Corrected(Format))}, CultureInfo.InvariantCulture)";

        return IsHole ? "{" + call + "}" : call;
    }
}

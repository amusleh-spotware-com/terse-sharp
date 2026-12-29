using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DateCreations
{
    public static bool MayCreate(BaseObjectCreationExpressionSyntax creation, FrozenSet<string> types) => creation switch
    {
        ObjectCreationExpressionSyntax { Type: QualifiedNameSyntax { Right: var name } } => types.Contains(name.Identifier.ValueText),
        ObjectCreationExpressionSyntax { Type: SimpleNameSyntax name } => types.Contains(name.Identifier.ValueText),
        ImplicitObjectCreationExpressionSyntax => true,
        _ => false,
    };

    public static SeparatedSyntaxList<ArgumentSyntax> ArgumentsOf(BaseObjectCreationExpressionSyntax creation) => creation.ArgumentList?.Arguments ?? default;

    public static string With(BaseObjectCreationExpressionSyntax creation, string added)
    {
        var callee = creation is ObjectCreationExpressionSyntax named ? "new " + named.Type : "new";

        return StringCalls.Rendered(callee, ArgumentsOf(creation), added);
    }
}

using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AotScope
{
    private static readonly FrozenSet<string> Markers = FrozenSet.Create(
        StringComparer.Ordinal,
        "RequiresUnreferencedCode",
        "RequiresUnreferencedCodeAttribute",
        "RequiresDynamicCode",
        "RequiresDynamicCodeAttribute",
        "RequiresAssemblyFiles",
        "RequiresAssemblyFilesAttribute",
        "UnconditionalSuppressMessage",
        "UnconditionalSuppressMessageAttribute");

    public static PublishModes Modes(RuleContext context) => context switch
    {
        { Model: null } => PublishModes.Every,
        { Project: { } project } => PublishModes.Read(project),
        _ => default,
    };

    public static bool IsDeclared(SyntaxNode node) => node
        .Ancestors()
        .OfType<MemberDeclarationSyntax>()
        .SelectMany(static member => member.AttributeLists)
        .SelectMany(static list => list.Attributes)
        .Any(static attribute => Markers.Contains(attribute.Name.GetLastToken().ValueText));

    public static bool Mentions(SyntaxNode node, string name) => node.FirstAncestorOrSelf<MemberDeclarationSyntax>()?
        .DescendantNodes()
        .OfType<IdentifierNameSyntax>()
        .Any(used => string.Equals(used.Identifier.ValueText, name, StringComparison.Ordinal)) is true;
}

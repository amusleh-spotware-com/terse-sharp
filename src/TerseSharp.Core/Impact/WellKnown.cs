using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal static class WellKnown
{
    private const string Builder = "AwaitOnCompleted";

    public static bool Holds(MemberDeclarationSyntax member) =>
        member.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().LastOrDefault() is { Name: var name } && Root(name) is "System";

    public static bool IsBuilt(MemberDeclarationSyntax member) =>
        member.Parent is TypeDeclarationSyntax type && (SurfaceSyntax.IsPartial(type) || type.Members.Any(static held => held is MethodDeclarationSyntax { Identifier.ValueText: Builder }));

    private static string Root(NameSyntax name) => name switch
    {
        QualifiedNameSyntax qualified => Root(qualified.Left),
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => string.Empty,
    };
}

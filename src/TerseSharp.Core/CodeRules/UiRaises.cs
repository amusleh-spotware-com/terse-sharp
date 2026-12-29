using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiRaises
{
    public static bool IsCentral(INamedTypeSymbol owner) => CodeOf(owner).Any(static node => node switch
    {
        MethodDeclarationSyntax method => method.Identifier.ValueText is "OnPropertyChanged",
        InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: var name }] } call => CallSyntax.NameOf(call.Expression) is "OnPropertyChanged" && IsEveryName(name),
        _ => false,
    });

    public static bool Tells(UiObservable source, string property) =>
        UiMarks.Mention(source.Member, property) || CodeOf(source.Owner).Any(node => IsNameOf(node, property));

    public static bool TellsCommand(UiObservable source, string command) =>
        UiMarks.Mention(source.Member, command) || CodeOf(source.Owner).OfType<InvocationExpressionSyntax>().Any(call => Refreshes(call.Expression, command));

    private static IEnumerable<SyntaxNode> CodeOf(INamedTypeSymbol owner) => owner.DeclaringSyntaxReferences
        .Where(static part => !GeneratedCode.IsGeneratedName(part.SyntaxTree.FilePath))
        .SelectMany(static part => part.GetSyntax().DescendantNodes(static node => node is not AttributeListSyntax));

    private static bool IsEveryName(ExpressionSyntax name) => name.ToString() is "null" or "\"\"" or "string.Empty" or "String.Empty";

    private static bool IsNameOf(SyntaxNode node, string property) => node switch
    {
        LiteralExpressionSyntax text => UiMarks.Names(text, property),
        InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: var named }] } call => CallSyntax.NameOf(call.Expression) is "nameof" && CallSyntax.NameOf(named).Equals(property, StringComparison.Ordinal),
        _ => false,
    };

    private static bool Refreshes(ExpressionSyntax callee, string command) =>
        CallSyntax.NameOf(callee) is "NotifyCanExecuteChanged"
        && CallSyntax.ReceiverOf(callee) is { } receiver
        && MayName(CallSyntax.NameOf(receiver), command);

    private static bool MayName(string told, string command) =>
        told.Equals(command, StringComparison.Ordinal) || !told.EndsWith("Command", StringComparison.Ordinal);
}

internal static class UiMarks
{
    public static AttributeSyntax? Find(MemberDeclarationSyntax member, string attribute) => member.AttributeLists
        .SelectMany(static list => list.Attributes)
        .FirstOrDefault(mark => IsNamed(mark.Name, attribute));

    public static bool Mention(MemberDeclarationSyntax member, string name) =>
        member.AttributeLists.SelectMany(static list => list.DescendantNodes()).Any(node => Names(node, name));

    public static bool Names(SyntaxNode node, string name) => node switch
    {
        IdentifierNameSyntax used => used.Identifier.ValueText.Equals(name, StringComparison.Ordinal),
        LiteralExpressionSyntax text => text.Token.ValueText.Equals(name, StringComparison.Ordinal),
        _ => false,
    };

    private static bool IsNamed(NameSyntax mark, string attribute)
    {
        var name = (mark is QualifiedNameSyntax qualified ? qualified.Right : mark).ToString().AsSpan();

        return (name.EndsWith("Attribute", StringComparison.Ordinal) ? name[..^"Attribute".Length] : name).Equals(attribute, StringComparison.Ordinal);
    }
}

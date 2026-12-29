using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EventRules
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Events, [SyntaxKind.EventFieldDeclaration, SyntaxKind.EventDeclaration], Declared),
        .. EventLambdaShapes.Rules,
    ];

    private static ImmutableArray<RuleHit> Declared(SyntaxNode node, RuleContext context) => node switch
    {
        MemberDeclarationSyntax member when member.Modifiers.Any(SyntaxKind.OverrideKeyword) => [],
        EventFieldDeclarationSyntax fields => [.. fields.Declaration.Variables.Where(variable => !Implements(variable, context)).Select(variable => Hit(variable.Identifier.ValueText, fields.Declaration.Type, variable))],
        EventDeclarationSyntax { ExplicitInterfaceSpecifier: null } custom when !IsRouted(custom) && !Implements(custom, context) => [Hit(custom.Identifier.ValueText, custom.Type, custom)],
        _ => [],
    };

    private static RuleHit Hit(string name, TypeSyntax type, SyntaxNode at) => PayloadOf(type) is { } payload
        ? new("declares the event " + name, "return the " + payload + ", take a callback, or offer IDisposable Subscribe(Action<" + payload + "> handler), IObservable<" + payload + ">, Channel<" + payload + "> or IAsyncEnumerable<" + payload + ">") { At = at }
        : new("declares the event " + name, "return a value, take a callback, or offer IDisposable Subscribe(Action handler), IObservable<T>, Channel<T> or IAsyncEnumerable<T>") { At = at };

    private static string? PayloadOf(TypeSyntax type) => type switch
    {
        NullableTypeSyntax nullable => PayloadOf(nullable.ElementType),
        QualifiedNameSyntax qualified => PayloadOf(qualified.Right),
        GenericNameSyntax { Identifier.ValueText: "EventHandler" or "Action", TypeArgumentList.Arguments: [var payload] } => payload.ToString(),
        _ => null,
    };

    private static bool IsRouted(EventDeclarationSyntax custom) => custom.DescendantNodes()
        .OfType<InvocationExpressionSyntax>()
        .Any(static call => CallSyntax.NameOf(call.Expression) is "AddHandler");

    private static bool Implements(SyntaxNode declaration, RuleContext context) =>
        context.DeclaredBy(declaration) is IEventSymbol { ContainingType: { TypeKind: not TypeKind.Interface } owner } declared
        && owner.AllInterfaces
            .SelectMany(contract => contract.GetMembers(declared.Name))
            .Any(member => SymbolEqualityComparer.Default.Equals(owner.FindImplementationForInterfaceMember(member), declared));
}

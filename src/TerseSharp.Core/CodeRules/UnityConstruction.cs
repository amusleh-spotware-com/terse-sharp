using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnityConstruction
{
    private static readonly FrozenSet<string> Forbidden = FrozenSet.Create(
        StringComparer.Ordinal,
        "UnityEngine.Object.Instantiate",
        "UnityEngine.Object.FindObjectOfType",
        "UnityEngine.Object.FindObjectsOfType",
        "UnityEngine.Object.FindFirstObjectByType",
        "UnityEngine.Object.FindAnyObjectByType",
        "UnityEngine.Object.FindObjectsByType",
        "UnityEngine.GameObject.Find",
        "UnityEngine.GameObject.FindWithTag",
        "UnityEngine.GameObject.FindGameObjectWithTag",
        "UnityEngine.GameObject.FindGameObjectsWithTag",
        "UnityEngine.Component.transform",
        "UnityEngine.Component.gameObject",
        "UnityEngine.Component.GetComponent",
        "UnityEngine.Component.GetComponents",
        "UnityEngine.Component.GetComponentInChildren",
        "UnityEngine.Component.GetComponentsInChildren",
        "UnityEngine.Component.GetComponentInParent",
        "UnityEngine.Component.TryGetComponent",
        "UnityEngine.MonoBehaviour.StartCoroutine",
        "UnityEngine.MonoBehaviour.InvokeRepeating",
        "UnityEngine.ScriptableObject.CreateInstance",
        "UnityEngine.Resources.Load",
        "UnityEngine.Resources.LoadAll",
        "UnityEngine.Random.Range",
        "UnityEngine.Random.value",
        "UnityEngine.Time.time",
        "UnityEngine.Time.deltaTime",
        "UnityEngine.LayerMask.NameToLayer",
        "UnityEngine.LayerMask.GetMask",
        "UnityEngine.Application.persistentDataPath",
        "UnityEngine.Camera.main");

    private static readonly FrozenSet<string> Names = Forbidden.Select(static member => member[(member.LastIndexOf('.') + 1)..]).ToFrozenSet(StringComparer.Ordinal);

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Unity, [SyntaxKind.IdentifierName, SyntaxKind.GenericName], TooEarly),
    ];

    private static ImmutableArray<RuleHit> TooEarly(SyntaxNode node, RuleContext context)
    {
        if (node is not SimpleNameSyntax name || !Names.Contains(name.Identifier.ValueText) || PlaceOf(name) is not { } place)
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        if (!IsForbidden(context.SymbolOf(name)) || UnityTypes.IsNameOnly(name) || EventOf(UnityTypes.Owner(name, context)) is not { } ready)
            return [];

        var whole = UnityTypes.Whole(name);

        return [new("uses " + RuleGuards.Shown(whole) + " in the " + place + ", before Unity allows it", "move it to " + ready) { At = whole }];
    }

    private static string? PlaceOf(SimpleNameSyntax name) => AsyncScope.FunctionOf(name) switch
    {
        ConstructorDeclarationSyntax maker when !IsStatic(maker) => "constructor of " + maker.Identifier.ValueText,
        FieldDeclarationSyntax field when !IsStatic(field) && name.FirstAncestorOrSelf<VariableDeclaratorSyntax>() is { } variable => "initializer of " + variable.Identifier.ValueText,
        PropertyDeclarationSyntax { Initializer: { } initial } property when !IsStatic(property) && initial.Span.Contains(name.Span) => "initializer of " + property.Identifier.ValueText,
        _ => null,
    };

    private static bool IsStatic(MemberDeclarationSyntax member) => member.Modifiers.Any(SyntaxKind.StaticKeyword);

    private static bool IsForbidden(ISymbol? member) =>
        member is { ContainingType: { } owner } && Forbidden.Contains(RuleGuards.FullName(owner) + "." + member.Name);

    private static string? EventOf(INamedTypeSymbol? owner) => owner switch
    {
        _ when UnityTypes.IsBehaviour(owner) => "Awake",
        _ when RuleGuards.IsOrDerivesFrom(owner, "UnityEngine.ScriptableObject") => "OnEnable",
        _ => null,
    };
}

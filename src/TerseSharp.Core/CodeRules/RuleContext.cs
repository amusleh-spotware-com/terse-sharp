using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record RuleContext(PolicyOptions Options, SemanticModel? Model)
{
    public string Path { get; init; } = "";

    public Project? Project { get; init; }

    public Project? Edited { get; init; }

    public ImmutableArray<Compilation> Compilations { get; init; } = [];

    public CancellationToken Token { get; init; }

    public ConcurrentDictionary<string, byte> Skipped { get; init; } = [];

    public ConcurrentDictionary<string, byte> Notes { get; init; } = [];

    public bool IsTest => Project is { } owner && TestScope.IsTest(owner);

    public ITypeSymbol? TypeOf(ExpressionSyntax expression) => Model?.GetTypeInfo(expression, Token).Type;

    public ITypeSymbol? ConvertedTypeOf(ExpressionSyntax expression) => Model?.GetTypeInfo(expression, Token).ConvertedType;

    public ISymbol? SymbolOf(SyntaxNode node) => Model?.GetSymbolInfo(node, Token).Symbol;

    public ISymbol? DeclaredBy(SyntaxNode node) => Model?.GetDeclaredSymbol(node, Token);

    public Optional<object?> ConstantOf(ExpressionSyntax expression) => Model?.GetConstantValue(expression, Token) ?? default;

    public bool Compiles(LanguageFeature feature) =>
        !Compilations.IsDefaultOrEmpty && Compilations.All(compilation => FeatureProbe.Compiles(compilation, feature));

    public bool CompilesOrSkips(PolicyRule rule, LanguageFeature feature)
    {
        if (Compiles(feature))
            return true;

        Skipped.TryAdd(string.Create(CultureInfo.InvariantCulture, $"{PolicyRules.Of(rule).Key} - {feature} does not compile in every target of {Project?.Name ?? Path}"), 0);

        return false;
    }

    public bool Resolves(string type, string? member = null) =>
        !Compilations.IsDefaultOrEmpty
        && Compilations.All(compilation => compilation.GetTypesByMetadataName(type).Any(found => member is null || !found.GetMembers(member).IsEmpty));

    public bool References(string type) =>
        Compilations.Any(compilation => !compilation.GetTypesByMetadataName(type).IsEmpty);

    public ImmutableArray<string> Settings(PolicyRule rule, string name) =>
        Options.Settings.TryGetValue(PolicyRuleSettings.Key(PolicyRules.Of(rule), name), out var values) ? values : [];

    public string? Setting(PolicyRule rule, string name) => Settings(rule, name) is [var value, ..] ? value : null;
}

using System.Buffers;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class NamePattern
{
    private const string Matcher = "Microsoft.CodeAnalysis.PatternMatching.PatternMatcher, Microsoft.CodeAnalysis.Workspaces";
    private const string SimpleMatcher = "Microsoft.CodeAnalysis.PatternMatching.PatternMatcher+SimplePatternMatcher, Microsoft.CodeAnalysis.Workspaces";
    private const string Extensions = "Microsoft.CodeAnalysis.PatternMatching.PatternMatcherExtensions, Microsoft.CodeAnalysis.Workspaces";

    private static readonly SymbolDisplayFormat Dotted = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        extensionMethodStyle: SymbolDisplayExtensionMethodStyle.StaticMethod);

    private static readonly SearchValues<char> Plain = SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789");

    public static readonly bool IsKnown = IsReached();

    private readonly string ordered;
    private readonly bool isCased;
    private readonly object? name;
    private readonly object? container;

    public NamePattern(string query)
    {
        var dot = query.LastIndexOf('.');

        Text = query[(dot + 1)..];
        name = IsKnown ? Created(Text, null, includeMatchedSpans: false) : null;
        container = dot < 0 || !IsKnown ? null : Contained(null, query[..dot], includeMatchedSpans: false, null);
        Mask = DeclaredNameMask.Pattern(query);
        ordered = Text.AsSpan().ContainsAnyExcept(Plain) ? string.Empty : Text.ToLowerInvariant();
        isCased = ordered.Length > 0 && Text.AsSpan().ContainsAnyInRange('A', 'Z');
    }

    public string Text { get; }

    public ulong Mask { get; }

    public bool Matches(string candidate) => MayMatch(candidate) && (IsSpelledIn(candidate) || (name is { } matcher && IsMatch(null, matcher, candidate)));

    private bool IsSpelledIn(string candidate) => ordered.Length > 0
        && (candidate.StartsWith(Text, StringComparison.OrdinalIgnoreCase) || (isCased && candidate.Contains(Text, StringComparison.Ordinal)));

    private bool MayMatch(ReadOnlySpan<char> candidate)
    {
        var at = 0;

        foreach (var character in candidate)
        {
            if (at == ordered.Length || character > '\u007f')
                return true;

            at += (character | ' ') == ordered[at] ? 1 : 0;
        }

        return at == ordered.Length;
    }

    public bool Within(ISymbol symbol) =>
        container is null || IsMatch(null, container, symbol.ContainingSymbol?.ToDisplayString(Dotted));

    private static bool IsReached()
    {
        try
        {
            return IsMatch(null, Created("Name", null, includeMatchedSpans: false), "Name") && Contained(null, "Space", includeMatchedSpans: false, null) is not null;
        }
        catch (Exception moved) when (moved is MissingMemberException or TypeLoadException or NotSupportedException)
        {
            return false;
        }
    }

    [UnsafeAccessor(UnsafeAccessorKind.Constructor)]
    [return: UnsafeAccessorType(SimpleMatcher)]
    private static extern object Created(string pattern, CultureInfo? culture, bool includeMatchedSpans);

    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "CreateDotSeparatedContainerMatcher")]
    [return: UnsafeAccessorType(Matcher)]
    private static extern object? Contained([UnsafeAccessorType(Matcher)] object? owner, string? pattern, bool includeMatchedSpans, CultureInfo? culture);

    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "Matches")]
    private static extern bool IsMatch([UnsafeAccessorType(Extensions)] object? owner, [UnsafeAccessorType(Matcher)] object matcher, string? candidate);
}

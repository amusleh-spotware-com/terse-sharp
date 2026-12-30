using Microsoft.CodeAnalysis;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core;

internal sealed record RazorChildContent(RazorTags Tags)
{
    private const string ImplicitName = "ChildContent";

    public IEnumerable<RazorElement> Components =>
        Tags.Document.Elements.Where(element => element.LooksLikeComponent && !IsParameterOfParent(element));

    public static RazorChildContent Within(RazorContext context) => new(new RazorTags(context.Document, context.Compilation, context.Scopes));

    public IEnumerable<RazorParameter> Missing(RazorElement element, RazorComponent component) => component.Parameters
        .Where(parameter => parameter.Required && !RazorGivenParameters.Holds(element, parameter.Name) && !IsNested(element, component.Type, parameter.Name));

    private bool IsParameterOfParent(RazorElement element) =>
        Tags.Document.Elements.FirstOrDefault(candidate => IsChild(element, candidate)) is { } parent
        && IsFragment(Tags.TypeOf(parent), element.TagName);

    private bool IsNested(RazorElement element, INamedTypeSymbol component, string name)
    {
        if (!IsFragment(component, name))
            return false;

        var named = Tags.Document.Elements.Where(child => IsChild(child, element) && IsFragment(component, child.TagName)).ToArray();

        return named.Length is 0
            ? string.Equals(name, ImplicitName, StringComparison.Ordinal) && !element.SelfClosing && HasContent(Tags.Document.Text.AsSpan(element.Span.End))
            : named.Any(child => string.Equals(child.TagName, name, StringComparison.Ordinal));
    }

    private static bool IsChild(RazorElement child, RazorElement parent) =>
        child.Path.LastIndexOf('/') == parent.Path.Length && child.Path.StartsWith(parent.Path, StringComparison.Ordinal);

    private static bool IsFragment(INamedTypeSymbol? component, string name)
    {
        for (var type = component; type is not null; type = type.BaseType)
        {
            if (type.GetMembers(name).OfType<IPropertySymbol>().Any(IsFragment))
                return true;
        }

        return false;
    }

    private static bool IsFragment(IPropertySymbol property) =>
        property.Type is INamedTypeSymbol type
        && RuleGuards.FullName(type) is "Microsoft.AspNetCore.Components.RenderFragment" or "Microsoft.AspNetCore.Components.RenderFragment`1"
        && BlazorTypes.Has(property, BlazorTypes.Parameter);

    private static bool HasContent(ReadOnlySpan<char> following)
    {
        var text = following.TrimStart();

        return text switch
        {
            [] or ['<', '/', ..] => false,
            ['@', '*', ..] => HasContent(After(text, "*@")),
            ['<', '!', '-', '-', ..] => HasContent(After(text, "-->")),
            _ => true,
        };
    }

    private static ReadOnlySpan<char> After(ReadOnlySpan<char> text, string end) =>
        text.IndexOf(end, StringComparison.Ordinal) is >= 0 and var at ? text[(at + end.Length)..] : [];
}

using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core;

internal static class RazorValidationStaticForms
{
    private const string Name = "@formname";

    public static IEnumerable<RazorFinding> Judge(RazorValidationPage page) => page.Document.Elements
        .Select(element => (Unnamed(page, element) ?? Unprotected(page, element))?.PlacedOn(page, element.Line))
        .OfType<RazorFinding>();

    private static RazorFault? Unnamed(RazorValidationPage page, RazorElement form) =>
        NeedsName(page, form) && IsStatic(page)
            ? new("RZR014", form.TagName, "UNNAMED_FORM", "a statically rendered form is posted by name, so this one answers 400 - add " + (page.Tags.IsEditForm(form) ? "FormName" : Name))
            : null;

    private static bool IsStatic(RazorValidationPage page) =>
        page.Component is { } component && page.Document.Value("rendermode") is null && BlazorTypes.IsFormBound(component);

    private static bool NeedsName(RazorValidationPage page, RazorElement form) => page.Tags.IsEditForm(form)
        ? !HasAny(form, "FormName", "@attributes") && !IsMethod(form, "get")
        : IsPost(form) && HasAny(form, "@onsubmit") && !HasAny(form, Name, "@attributes");

    private static bool HasAny(RazorElement form, params ReadOnlySpan<string> names)
    {
        foreach (var name in names)
        {
            if (form.Attribute(name) is not null)
                return true;
        }

        return false;
    }

    private static RazorFault? Unprotected(RazorValidationPage page, RazorElement form) =>
        IsPost(form) && HasAny(form, Name) && !IsProtected(page, form)
            ? new("RZR014", form.TagName, "MISSING_ANTIFORGERY", "a plain form carries no antiforgery token, so the post answers 400 - add <AntiforgeryToken /> inside it")
            : null;

    private static bool IsPost(RazorElement element) => element.TagName.Equals("form", StringComparison.OrdinalIgnoreCase) && IsMethod(element, "post");

    private static bool IsMethod(RazorElement element, string method) => method.Equals(element.Attribute("method")?.Value, StringComparison.OrdinalIgnoreCase);

    private static bool IsProtected(RazorValidationPage page, RazorElement form) =>
        page.Tags.ComponentsIn(form).Any(element => element.TagName.EndsWith("AntiforgeryToken", StringComparison.Ordinal) || !page.Tags.IsBuiltIn(element))
        || page.Document.Values("attribute").Any(static value => value.Contains("RequireAntiforgeryToken", StringComparison.Ordinal));
}

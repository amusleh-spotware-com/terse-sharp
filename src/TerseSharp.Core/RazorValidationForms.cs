namespace TerseSharp.Core;

internal static class RazorValidationForms
{
    public static IEnumerable<RazorFinding> Judge(RazorValidationPage page) => page.Document.Elements
        .SelectMany(element => Faults(page, element).Select(fault => fault?.PlacedOn(page, element.Line)))
        .OfType<RazorFinding>();

    private static RazorFault?[] Faults(RazorValidationPage page, RazorElement element) => page.Tags.IsEditForm(element)
        ? [Sources(element), Renewed(element), RazorValidationValidators.Fault(page, element)]
        : [Submits(element)];

    private static RazorFault? Sources(RazorElement form) => (form.Attribute("Model"), form.Attribute("EditContext")) switch
    {
        (not null, not null) => Source(form, "has both Model and EditContext"),
        (null, null) when form.Attribute("@attributes") is null => Source(form, "has neither Model nor EditContext"),
        _ => null,
    };

    private static RazorFault Source(RazorElement form, string fault) =>
        new("RZR012", form.TagName, "FORM_SOURCE", fault + ", it takes exactly one - InvalidOperationException at render");

    private static RazorFault? Renewed(RazorElement form) =>
        form.Attribute("Model") is { } model && IsCreation(model.Expression.AsSpan().Trim())
            ? new("RZR013", form.TagName + ".Model", "NEW_MODEL", "creates a new model on every render, so the input is lost - keep it in a field")
            : null;

    private static bool IsCreation(ReadOnlySpan<char> expression) =>
        expression.StartsWith("new ", StringComparison.Ordinal) || expression.StartsWith("new(", StringComparison.Ordinal);

    private static RazorFault? Submits(RazorElement element) =>
        IsButton(element) && !DecidesItsType(element) && IsInForm(element.Path)
            ? new("RZR015", element.TagName, "SUBMITS", "a button without type submits the form as well as running @onclick - add type=\"button\"")
            : null;

    private static bool IsButton(RazorElement element) =>
        element.TagName.Equals("button", StringComparison.OrdinalIgnoreCase) && element.Attribute("@onclick") is not null;

    private static bool DecidesItsType(RazorElement button) =>
        button.Attribute("type") is not null || button.Attribute("@attributes") is not null || button.Attribute("@onclick:preventDefault") is not null;

    private static bool IsInForm(ReadOnlySpan<char> path)
    {
        foreach (var range in path.Split('/'))
        {
            var segment = path[range];
            var name = segment.IndexOf('[') is >= 0 and var index ? segment[..index] : segment;

            if (name is "EditForm" or "form")
                return true;
        }

        return false;
    }
}

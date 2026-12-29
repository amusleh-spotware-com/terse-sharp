using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class XamlTwoWay
{
    public const string Id = "XAML007";

    public static IEnumerable<XamlFault> Judge(XamlSite site) => XamlMarkup.Properties(site.Element)
        .Where(IsTwoWay)
        .Select(target => ReadOnly(site, target) ?? XamlConverters.Fault(site.Page, target))
        .OfType<XamlFault>();

    public static bool IsTwoWay(XAttribute target) => XamlExtension.BindingOf(target) is { } binding && binding.Argument("Mode") switch
    {
        "TwoWay" or "OneWayToSource" => true,
        null or "Default" => IsEdited(target) || IsShown(target),
        _ => false,
    };

    public static bool IsEdited(XAttribute target) => (target.Parent?.Name.LocalName, target.Name.LocalName) switch
    {
        ("TextBox" or "ComboBox", "Text") or ("Slider", "Value") => true,
        ("CheckBox" or "RadioButton" or "ToggleButton" or "MenuItem", "IsChecked") => true,
        ("ComboBox" or "ListBox" or "ListView" or "DataGrid" or "TabControl", "SelectedItem" or "SelectedIndex" or "SelectedValue") => true,
        _ => false,
    };

    private static bool IsShown(XAttribute target) =>
        (target.Parent?.Name.LocalName, target.Name.LocalName) is ("ProgressBar", "Value") or ("Run", "Text");

    private static XamlFault? ReadOnly(XamlSite site, XAttribute target) =>
        XamlExtension.BindingOf(target) is { } binding && site.Bound(binding) is { ContainingType.TypeKind: not TypeKind.Interface, SetMethod: null or { DeclaredAccessibility: not Accessibility.Public } } property
            ? XamlFault.Place(
                Id,
                target,
                "writes " + target.Name.LocalName + " back to " + property.ContainingType.Name + "." + property.Name + ", which has no public setter, and that throws",
                "bind with Mode=OneWay, or give " + property.Name + " a public setter")
            : null;
}

internal static class XamlConverters
{
    public static XamlFault? Fault(XamlPage page, XAttribute target) =>
        IsWritten(target) && page.Types?.OfElement(ResourceOf(page, target)) is { } converter && Throws(converter)
            ? XamlFault.Place(
                XamlTwoWay.Id,
                target,
                "writes " + target.Name.LocalName + " back through " + converter.Name + ", whose ConvertBack throws",
                "bind with Mode=OneWay, or implement ConvertBack")
            : null;

    private static bool IsWritten(XAttribute target) =>
        XamlTwoWay.IsEdited(target)
        && XamlExtension.BindingOf(target)?.Argument("UpdateSourceTrigger") is not "Explicit"
        && !XamlMarkup.Properties(target.Parent!).Any(static property => property.Name.LocalName is "IsReadOnly" or "IsEnabled" or "IsHitTestVisible");

    private static XElement? ResourceOf(XamlPage page, XAttribute target) =>
        XamlExtension.Parse(XamlExtension.BindingOf(target)?.Argument("Converter")) is { Name: "StaticResource", Positional: { } key } ? page.Resource(key) : null;

    private static bool Throws(INamedTypeSymbol converter) =>
        XamlBindingService.Members(converter, "ConvertBack") is [IMethodSymbol { DeclaringSyntaxReferences: [var declared] }]
        && declared.GetSyntax() is MethodDeclarationSyntax { ExpressionBody.Expression: ThrowExpressionSyntax } or MethodDeclarationSyntax { Body.Statements: [ThrowStatementSyntax] };
}

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

public static partial class OutlineService
{
    private readonly record struct TypePart(string Label, MemberDeclarationSyntax Declaration, SemanticModel Model);

    private readonly record struct PartTally(int Shown, int Omitted);

    private readonly record struct PartView(ResponseBuilder Response, OutlineFormat Format, IReadOnlySet<string> Overloaded)
    {
        public bool IsNarrowed => Format.Contains is { Length: > 0 };

        public bool IsFull(PartTally tally) => !IsNarrowed && !Format.All && tally.Shown >= MaxListedMembers;
    }

    private static async Task<Result<string>> DeclaredAsync(
        LoadedWorkspace workspace,
        ISymbol symbol,
        OutlineFormat format,
        CancellationToken cancellationToken)
    {
        List<TypePart> parts = [];

        foreach (var reference in DeclaredParts.InOrder(symbol))
        {
            if (await PartAsync(workspace, reference, cancellationToken).ConfigureAwait(false) is not { } part)
                return Result.Fail<string>(Errors.SymbolNotFound(SymbolId.From(symbol).Value, []));

            parts.Add(part);
        }

        return Result.Ok(parts is [var only]
            ? Render("get_type_outline", symbol.Name, [only.Declaration], only.Model, format)
            : RenderParts(symbol, parts, format));
    }

    private static async Task<TypePart?> PartAsync(LoadedWorkspace workspace, SyntaxReference reference, CancellationToken cancellationToken)
    {
        var node = await reference.GetSyntaxAsync(cancellationToken).ConfigureAwait(false);

        if (node is not MemberDeclarationSyntax declaration || !IsTypeDeclaration(declaration))
            return null;

        return workspace.Solution.GetDocument(node.SyntaxTree) is { } document
            && await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is { } model
            ? new TypePart(DeclaredParts.Label(workspace.Root, node.GetLocation()), declaration, model)
            : null;
    }

    private static string RenderParts(ISymbol type, List<TypePart> parts, OutlineFormat format)
    {
        var response = new ResponseBuilder("get_type_outline", type.Name).Summary(1, 1, "types");
        var total = parts.Sum(static part => Countable(part.Declaration));
        var files = parts.Select(static part => part.Label).Distinct(StringComparer.Ordinal).Count();

        response.Line(string.Create(
            CultureInfo.InvariantCulture,
            $"{Reference(type, format.Ids, Never)}  {SymbolFormat.Kind(type)} {SymbolFormat.Accessibility(type)}  parts={files}"));

        var view = new PartView(response, format, Overloaded(parts[0].Declaration, parts[0].Model));
        var tally = AppendParts(view, parts);

        Counted(response, format, tally.Shown, total, tally.Omitted);

        if (tally.Omitted is 0 && !view.IsNarrowed && total >= WideOutline)
            response.Offer("contains", string.Create(CultureInfo.InvariantCulture, $"{total} members - narrow with contains="));

        return response.ToString();
    }

    private static PartTally AppendParts(PartView view, List<TypePart> parts)
    {
        var tally = default(PartTally);
        var label = string.Empty;

        foreach (var part in parts)
        {
            if (!string.Equals(label, part.Label, StringComparison.Ordinal) && IsShown(view, part))
            {
                view.Response.Line("part " + part.Label);
                label = part.Label;
            }

            tally = AppendPart(view, part, tally);
        }

        return tally;
    }

    private static PartTally AppendPart(PartView view, TypePart part, PartTally before)
    {
        var tally = before;

        foreach (var member in Members(part.Declaration))
            tally = Added(view, part, member, tally);

        if (InactiveMembers.Note(part.Declaration, part.Model, view.Format.Contains) is { } inactive)
            view.Response.Line(inactive);

        return tally;
    }

    private static PartTally Added(PartView view, TypePart part, MemberDeclarationSyntax member, PartTally tally) =>
        (IsTypeDeclaration(member), view.IsFull(tally)) switch
        {
            (true, _) => tally,
            (_, true) => tally with { Omitted = tally.Omitted + 1 },
            _ => Appends(view, part, member) ? tally with { Shown = tally.Shown + 1 } : tally,
        };

    private static bool Appends(PartView view, TypePart part, MemberDeclarationSyntax member) =>
        view.IsNarrowed && member is BaseFieldDeclarationSyntax field
            ? AppendFields(view.Response, field, part.Model, view.Format, [])
            : AppendMember(view.Response, member, part.Model, view.Format, view.Overloaded) is not null;

    private static bool IsShown(PartView view, TypePart part) =>
        !view.IsNarrowed || Members(part.Declaration)
            .Where(static member => !IsTypeDeclaration(member))
            .SelectMany(member => Symbols(member, part.Model))
            .Any(symbol => Wanted(symbol, view.Format.Contains));

    private static IEnumerable<ISymbol> Symbols(MemberDeclarationSyntax member, SemanticModel model) =>
        (member is BaseFieldDeclarationSyntax field
            ? field.Declaration.Variables.Select(variable => model.GetDeclaredSymbol(variable))
            : [model.GetDeclaredSymbol(member)]).OfType<ISymbol>();
}

using System.Text;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public static class InheritedOutline
{
    public static async Task<Result<string>> WithBasesAsync(LoadedWorkspace workspace, ISymbol symbol, OutlineService.TypeOutlineFormat format, CancellationToken cancellationToken)
    {
        var own = await OwnAsync(workspace, symbol, format, cancellationToken).ConfigureAwait(false);

        if (!own.IsOk || !format.Inherited || symbol is not INamedTypeSymbol { BaseType: { } first })
            return own;

        var outline = new StringBuilder(own.Value!.TrimEnd('\n'));
        var current = first;

        while (current is { SpecialType: not (SpecialType.System_Object or SpecialType.System_ValueType or SpecialType.System_Enum) } type)
        {
            outline.Append(await BaseAsync(workspace, type, format, cancellationToken).ConfigureAwait(false));
            current = type.BaseType;
        }

        return Result.Ok(outline.ToString());
    }

    private static Task<Result<string>> OwnAsync(LoadedWorkspace workspace, ISymbol symbol, OutlineService.TypeOutlineFormat format, CancellationToken cancellationToken) =>
        OutlineService.TypeAsync(workspace, symbol, format.Signatures, format.Ids, cancellationToken, format.ParameterNames, format.Contains, format.All);

    private static async Task<string> BaseAsync(LoadedWorkspace workspace, INamedTypeSymbol type, OutlineService.TypeOutlineFormat format, CancellationToken cancellationToken)
    {
        var outline = await OwnAsync(workspace, type.OriginalDefinition, format, cancellationToken).ConfigureAwait(false);

        return string.Create(CultureInfo.InvariantCulture, $"\ninherited from {SymbolId.From(type.OriginalDefinition).Value}\n{(outline.IsOk ? outline.Value!.TrimEnd('\n') : outline.Error!.Render())}");
    }

    public static async Task<string> AmbiguousOrRefusalAsync(
        LoadedWorkspace workspace,
        SourceService.AmbiguousRead read,
        OutlineService.TypeOutlineFormat format,
        CancellationToken cancellationToken)
    {
        var types = read.Error.Code is TerseErrorCode.AmbiguousSymbol
            ? await SymbolLookup.TypesOfOneNameAsync(workspace, read.SymbolId, read.Path, cancellationToken).ConfigureAwait(false)
            : [];

        return types.Count is 0
            ? read.Error.Render()
            : await EachAsync(workspace, types, format, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string> EachAsync(
        LoadedWorkspace workspace,
        IReadOnlyList<ISymbol> types,
        OutlineService.TypeOutlineFormat format,
        CancellationToken cancellationToken)
    {
        var response = new ResponseBuilder("get_type_outline", types[0].Name);

        foreach (var type in types)
        {
            var outline = await WithBasesAsync(workspace, type, format, cancellationToken).ConfigureAwait(false);
            response.Note(Headed(type, outline.IsOk ? outline.Value! : outline.Error!.Render()));
        }

        return response.Answered(types.Count, types.Count, "types").ToString();
    }

    private const string LoneCount = "1 types\n";

    internal static string Headed(ISymbol type, string outline)
    {
        var body = outline.AsSpan().TrimEnd('\n');

        return string.Concat(
            "type ",
            SymbolId.From(type).Value,
            "\n",
            body.StartsWith(LoneCount, StringComparison.Ordinal) ? body[LoneCount.Length..] : body);
    }
}

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;

namespace TerseSharp.Core;

public readonly record struct ResxUsage(string Relative, int Line, string Form, Confidence Confidence);

public static class ResxUsageService
{
    private static readonly string[] Extensions = [".cs", ".xaml", ".axaml", ".paml", ".cshtml", ".razor"];

    public static async Task<Result<string>> UsagesAsync(
        LoadedWorkspace workspace,
        string key,
        int maxResults,
        CancellationToken cancellationToken)
    {
        if (key is not { Length: > 0 })
        {
            return Result.Fail<string>(Errors.Blank("key"));
        }

        var (usages, composed) = await FoundAsync(workspace, key, cancellationToken).ConfigureAwait(false);

        return Result.Ok(Render(key, usages, composed, maxResults));
    }

    public static async Task<IReadOnlyList<ResxUsage>> AllAsync(LoadedWorkspace workspace, string key, CancellationToken cancellationToken) =>
        (await FoundAsync(workspace, key, cancellationToken).ConfigureAwait(false)).Usages;

    public static bool IsScannable(string path) => IsScannable(path.AsSpan());

    public static bool IsScannable(ReadOnlySpan<char> path) =>
        WorkspaceFiles.Matches(Path.GetExtension(path), Extensions)
        && !path.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase);

    public static HashSet<string> ResourceClassNames(IEnumerable<string> families)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var family in families)
        {
            names.Add(family);
            names.Add(ResxIdentifier.From(family));
        }

        return names;
    }

    private static async Task<(IReadOnlyList<ResxUsage> Usages, int Composed)> FoundAsync(LoadedWorkspace workspace, string key, CancellationToken cancellationToken)
    {
        var resourceClasses = ResourceClassNames(workspace.Indexes.Resx().Families.Select(static family => family.Name));
        var sweeping = LookupSweep.OfAsync(workspace.Indexes, workspace.Root, new ResxLookup(key, resourceClasses), cancellationToken);
        var exact = await ExactAsync(workspace, key, resourceClasses, cancellationToken).ConfigureAwait(false);
        var (textual, composed) = await sweeping.ConfigureAwait(false);
        var proven = exact.Select(static usage => (usage.Relative, usage.Line)).ToHashSet(LineComparer);

        return (Ordered(exact.Concat(textual.Where(usage => !proven.Contains((usage.Relative, usage.Line))))), composed);
    }

    private static readonly IEqualityComparer<(string Relative, int Line)> LineComparer = EqualityComparer<(string Relative, int Line)>.Create(
        static (left, right) => left.Line == right.Line && string.Equals(left.Relative, right.Relative, StringComparison.OrdinalIgnoreCase),
        static site => HashCode.Combine(site.Line, string.GetHashCode(site.Relative, StringComparison.OrdinalIgnoreCase)));

    private static async Task<IReadOnlyList<ResxUsage>> ExactAsync(
        LoadedWorkspace workspace,
        string key,
        IReadOnlySet<string> resourceClasses,
        CancellationToken cancellationToken)
    {
        var usages = new List<ResxUsage>();

        foreach (var symbol in await MembersAsync(workspace, key, resourceClasses, cancellationToken).ConfigureAwait(false))
            usages.AddRange(await ReferencesAsync(workspace, symbol, cancellationToken).ConfigureAwait(false));

        return usages;
    }

    private static async Task<IReadOnlyList<ISymbol>> MembersAsync(
        LoadedWorkspace workspace,
        string key,
        IReadOnlySet<string> resourceClasses,
        CancellationToken cancellationToken)
    {
        var found = new List<ISymbol>();

        foreach (var project in await ResxAccessors.ProjectsAsync(workspace, key, resourceClasses, cancellationToken).ConfigureAwait(false))
        {
            var compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);

            found.AddRange(Members(compilation, key, cancellationToken).Where(symbol => resourceClasses.Contains(symbol.ContainingType?.Name ?? string.Empty)));
        }

        return found;
    }

    private static IEnumerable<ISymbol> Members(Compilation? compilation, string key, CancellationToken cancellationToken) =>
        compilation is null
            ? []
            : compilation
                .GetSymbolsWithName(key, SymbolFilter.Member, cancellationToken)
                .Where(symbol => symbol is IPropertySymbol or IFieldSymbol);

    private static async Task<IEnumerable<ResxUsage>> ReferencesAsync(
        LoadedWorkspace workspace,
        ISymbol symbol,
        CancellationToken cancellationToken)
    {
        var references = await NamedReferences
            .FindAsync(workspace.Indexes, workspace.Solution, symbol, cancellationToken)
            .ConfigureAwait(false);

        return references
            .SelectMany(reference => reference.Locations)
            .Where(location => location.Location.IsInSource)
            .Select(location => Usage(workspace.Root, symbol, location));
    }

    private static ResxUsage Usage(string root, ISymbol symbol, ReferenceLocation location)
    {
        var span = location.Location.GetLineSpan();

        return new ResxUsage(
            PositionFormat.Relative(root, span.Path),
            span.StartLinePosition.Line + 1,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{TestScope.Of(root, location.Document)} {symbol.ContainingType?.Name}.{symbol.Name}{Container(location)}"),
            Confidence.Exact);
    }

    private static IReadOnlyList<ResxUsage> Ordered(IEnumerable<ResxUsage> usages) =>
    [
        .. usages
            .DistinctBy(usage => (usage.Relative, usage.Line, usage.Form))
            .OrderBy(usage => usage.Relative, StringComparer.Ordinal)
            .ThenBy(usage => usage.Line),
    ];

    private static string Render(string key, IReadOnlyList<ResxUsage> usages, int composed, int maxResults)
    {
        var response = new ResponseBuilder("resx_usages", key);

        response.Summary(ResultCap.Shown(usages.Count, maxResults), usages.Count, "usages", "maxResults=");
        response.Note(string.Create(CultureInfo.InvariantCulture, $"composedLookups={composed}{Advisory(usages.Count, composed)}"));

        foreach (var usage in usages.Capped(maxResults))
            response.Line(Describe(usage));

        return response.ToString();
    }

    private static string Advisory(int usages, int composed) => usages is 0 && composed > 0
        ? " - the solution builds resource keys at runtime, so 'no usages' is advisory, not proof"
        : string.Empty;

    private static string Describe(ResxUsage usage) => string.Create(
        CultureInfo.InvariantCulture,
        $"{usage.Relative}:{usage.Line}  {ConfidenceTag.Of(usage.Confidence)} {usage.Form}");

    private static string Container(ReferenceLocation location)
    {
        var node = location.Location.SourceTree?.GetRoot().FindNode(location.Location.SourceSpan);
        var method = node?.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();

        return method is null
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $"  in {Owner(method)}.{method.Identifier.ValueText}");
    }

    private static string Owner(SyntaxNode member) =>
        member.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText ?? "?";
}

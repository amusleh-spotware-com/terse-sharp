using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;

namespace TerseSharp.Core;

public static partial class SymbolLookup
{
    private const int NameCap = 100;

    public static Task<Result<ISymbol>> ResolveAsync(
    LoadedWorkspace workspace,
    string symbolId,
    CancellationToken cancellationToken) =>
    ResolveAsync(workspace, symbolId, null, cancellationToken);

    public static async Task<Result<ISymbol>> ResolveAsync(
        LoadedWorkspace workspace,
        string symbolId,
        string? path,
        CancellationToken cancellationToken,
        bool typesOnly = false,
        bool referenced = false) =>
        (await ResolveNotedAsync(workspace, symbolId, path, cancellationToken, typesOnly, referenced).ConfigureAwait(false)).Symbol;

    private static Result<ISymbol>? Typed(Result<ISymbol>? found, bool typesOnly) =>
        typesOnly && found is { IsOk: true, Value: not INamedTypeSymbol } ? null : found;

    private static async Task<Result<ISymbol>> ByNameAsync(
        LoadedWorkspace workspace,
        string text,
        bool typesOnly,
        bool referenced,
        CancellationToken cancellationToken)
    {
        if (SymbolReference.Parse(text) is not { } query)
            return Unparsed(text);

        var written = await WrittenAsync(workspace, query, cancellationToken).ConfigureAwait(false);

        if (written.IsSaturated)
            return Result.Fail<ISymbol>(Errors.SaturatedName(text, NameCap));

        if (written.Symbols is { Length: > 0 } settled)
            return Selected(text, settled, [], typesOnly);

        var found = (await SymbolSearch.FindAsync(workspace, query.Member, null, null, SearchCap, cancellationToken).ConfigureAwait(false)).Ranked;
        var named = Exactly(found, query.Member);
        var matches = named.Where(symbol => SymbolReference.Matches(symbol, query)).DistinctBy(Describe, StringComparer.Ordinal).ToArray();
        var saturated = Saturated(found, named);

        if (matches.Length is 0 || saturated)
        {
            if (await FallbackAsync(workspace, text, query, saturated, cancellationToken).ConfigureAwait(false) is { } fallback)
                return await Referenced(workspace, query, fallback, referenced, cancellationToken).ConfigureAwait(false);
        }

        return await Referenced(workspace, query, Selected(text, matches, found, typesOnly), referenced, cancellationToken).ConfigureAwait(false);
    }

    private static Result<ISymbol>? OnlyTypes(string text, ISymbol[] types, int dropped) => types.Length is 0 && dropped > 0
        ? Result.Fail<ISymbol>(Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"'{text}' names no type, and this parameter takes a containing type; {dropped} non-type symbol(s) also match this name"),
            "name the type that declares them, or take its documentation id from search_symbols kind=class"))
        : null;

    private static Result<ISymbol> Chosen(string text, ISymbol[] matches, IReadOnlyList<ISymbol> found) => matches switch
    {
        [var only] => Result.Ok(only),
        [] => Result.Fail<ISymbol>(Errors.SymbolNotFound(text, [.. found.Take(3).Select(Addressable)])),
        _ => Result.Fail<ISymbol>(Errors.AmbiguousName(
            text,
            [.. matches.Take(10).Select(symbol => SymbolId.From(symbol).Value)],
            matches.Length)),
    };

    private static string Describe(ISymbol symbol) => string.Create(
        CultureInfo.InvariantCulture,
        $"{symbol.ContainingAssembly?.Name ?? "-"}/{SymbolFormat.Location(symbol)}");

    public static async Task<IReadOnlyList<ISymbol>> FindAllAsync(
        LoadedWorkspace workspace,
        string symbolId,
        CancellationToken cancellationToken)
    {
        var candidates = await CandidatesAsync(workspace, symbolId, cancellationToken).ConfigureAwait(false);
        var found = await DeclaredInAsync(candidates, symbolId, cancellationToken).ConfigureAwait(false);

        return found is [] && candidates.Count < workspace.Solution.ProjectIds.Count
            ? await DeclaredInAsync([.. workspace.Solution.Projects], symbolId, cancellationToken).ConfigureAwait(false)
            : found;
    }

    private static async Task<ISymbol[]> DeclaredInAsync(IReadOnlyList<Project> candidates, string symbolId, CancellationToken cancellationToken)
    {
        var perProject = new ISymbol[candidates.Count][];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, candidates.Count),
            ParallelWork.Options(cancellationToken),
            async (index, token) =>
            {
                var compilation = await candidates[index].GetCompilationAsync(token).ConfigureAwait(false);

                perProject[index] = compilation is null
                    ? []
                    : [.. DocumentationCommentId.GetSymbolsForDeclarationId(symbolId, compilation)];
            }).ConfigureAwait(false);

        return [.. perProject.SelectMany(found => found)];
    }

    private static async Task<IReadOnlyList<Project>> CandidatesAsync(
        LoadedWorkspace workspace,
        string symbolId,
        CancellationToken cancellationToken)
    {
        string[] names = symbolId is ['T' or 'N', ..] || Container(symbolId) is not { Length: > 0 } container ? [LastSegment(symbolId)] : [LastSegment(symbolId), LastSegment(container)];
        var declaring = await DeclaringAsync(workspace, names, cancellationToken).ConfigureAwait(false);

        return declaring is [] ? [.. workspace.Solution.Projects] : declaring;
    }

    private static async Task<string[]> NearestAsync(
        LoadedWorkspace workspace,
        string symbolId,
        CancellationToken cancellationToken)
    {
        var name = LastSegment(symbolId);
        var container = Container(symbolId);
        var family = await FamilyMembersAsync(workspace, container, name, cancellationToken).ConfigureAwait(false);
        var found = await SymbolSearch.FindAsync(workspace, new SymbolSearchRequest(name, null, null, NearestPool) { WrittenOnly = true }, cancellationToken).ConfigureAwait(false);
        var strangers = found.Ranked.OrderByDescending(symbol => SharedNamespace(symbol, container));

        return [.. family.Concat(strangers).Select(symbol => SymbolId.From(symbol).Value).Distinct(StringComparer.Ordinal).Take(NearestShown)];
    }

    private static string LastSegment(string symbolId)
    {
        var signature = Signature(symbolId);
        var separator = signature.LastIndexOf('.');
        var name = separator < 0 ? signature : signature[(separator + 1)..];
        var arity = name.IndexOf('`');

        return new string(arity < 0 ? name : name[..arity]);
    }
    internal static string Addressable(ISymbol symbol) =>
        SymbolReference.RoundTrips(symbol) ? SymbolReference.Abbreviated(symbol, overloaded: true) : SymbolId.From(symbol).Value;

    private static async Task<SymbolResolution> ByIdAsync(
        LoadedWorkspace workspace,
        string requested,
        CancellationToken cancellationToken)
    {
        var matches = await FindAllAsync(workspace, requested, cancellationToken).ConfigureAwait(false);
        var distinct = matches.DistinctBy(Describe, StringComparer.Ordinal).ToArray();

        if (distinct.Length is 1)
            return new(Result.Ok(distinct[0]), false);

        if (distinct.Length > 1)
            return new(Result.Fail<ISymbol>(Errors.AmbiguousSymbol(requested, [.. distinct.Select(Describe)])), false);

        if (await FromNameAsync(workspace, requested, cancellationToken).ConfigureAwait(false) is { } named)
            return new(Result.Ok(named), true);

        var nearest = await NearestAsync(workspace, requested, cancellationToken).ConfigureAwait(false);

        return new(Result.Fail<ISymbol>(Errors.SymbolNotFound(requested, nearest)), false);
    }

    private static async ValueTask<bool> MayDeclareAsync(Document document, string name, CancellationToken cancellationToken) =>
        await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root || DeclaredNameIndex.Declares(root, name);

    private static async Task<Result<ISymbol>?> InFileAsync(
        LoadedWorkspace workspace,
        string text,
        string path,
        CancellationToken cancellationToken)
    {
        if (SymbolReference.Parse(text) is not { } query)
            return null;

        if (DocumentLookup.Find(workspace, path) is not { } document)
            return Result.Fail<ISymbol>(await MissingDocument.ReadAsync(workspace, path, cancellationToken).ConfigureAwait(false));

        var searched = SymbolReference.Searched(query);
        var declared = await MayDeclareAsync(document, searched, cancellationToken).ConfigureAwait(false)
            ? await SymbolFinder.FindSourceDeclarationsAsync(document.Project, searched, ignoreCase: false, cancellationToken).ConfigureAwait(false)
            : [];

        ISymbol[] matches = [.. SymbolReference.Expanded(declared, query)
        .Where(symbol => DeclaredIn(symbol, document.FilePath) && SymbolReference.Matches(symbol, query))
        .DistinctBy(Describe, StringComparer.Ordinal)];

        return Scoped(text, matches.Length > 0 ? matches : await ExplicitInFileAsync(document, query, cancellationToken).ConfigureAwait(false));
    }

    private static Result<ISymbol>? Scoped(string text, ISymbol[] matches) => matches switch
    {
        [var only] => Result.Ok(only),
        [] => null,
        _ => Result.Fail<ISymbol>(Errors.AmbiguousName(
            text,
            [.. matches.Take(10).Select(symbol => SymbolId.From(symbol).Value)],
            matches.Length)),
    };

    private static bool DeclaredIn(ISymbol symbol, string? filePath) =>
        filePath is { Length: > 0 } && symbol.DeclaringSyntaxReferences.Any(reference =>
            string.Equals(reference.SyntaxTree.FilePath, filePath, StringComparison.OrdinalIgnoreCase));

    private static Result<ISymbol> Unparsed(string text) => Result.Fail<ISymbol>(Errors.Invalid(
        string.Create(CultureInfo.InvariantCulture, $"'{text}' is neither a symbol id nor a name"),
        "pass a documentation id such as M:Ns.Type.Member(Ns.Arg), or a name such as Type.Member"));

    private static async Task<Result<ISymbol>?> ByContainerAsync(
            LoadedWorkspace workspace,
            string text,
            SymbolQuery query,
            CancellationToken cancellationToken)
    {
        if (query.ContainingType is not { Length: > 0 } qualifier)
            return null;

        var name = qualifier[(qualifier.LastIndexOf('.') + 1)..];
        var types = (await SymbolSearch.FindAsync(workspace, name, null, null, SearchCap, cancellationToken).ConfigureAwait(false)).Ranked;
        var named = Named(types, name);

        if (Saturated(types, named))
            return null;

        return Scoped(text, Declared(named, query)) ?? Unmatched(text, named, query);
    }

    private static ISymbol[] Declared(IReadOnlyList<INamedTypeSymbol> types, SymbolQuery query) =>
        [
            .. types
            .SelectMany(type => Spelled(type, query.Member))
            .Where(symbol => SymbolReference.Matches(symbol, query))
            .DistinctBy(Describe, StringComparer.Ordinal),
        ];

    private static INamedTypeSymbol[] Named(IReadOnlyList<ISymbol> types, string name) =>
        [
            .. types
        .OfType<INamedTypeSymbol>()
        .Where(type => string.Equals(type.Name, name, StringComparison.Ordinal))
        .DistinctBy(Describe, StringComparer.Ordinal),
    ];

    private static string[] Nearest(INamedTypeSymbol type, string member) =>
    [
        .. type.GetMembers()
        .Where(Listable)
        .OrderBy(symbol => Overlaps(SimpleName(symbol), member) ? 0 : 1)
        .ThenByDescending(symbol => SimpleName(symbol).AsSpan().CommonPrefixLength(member.AsSpan()))
        .ThenBy(SimpleName, StringComparer.Ordinal)
        .Select(Addressable)
        .Distinct(StringComparer.Ordinal),
    ];

    private static Result<ISymbol>? Unmatched(string text, INamedTypeSymbol[] types, SymbolQuery query) => types is [var only]
        ? Result.Fail<ISymbol>(Errors.NoSuchMember(text, SymbolReference.Simple(only), Nearest(only, query.Member)))
        : null;

    private const int MaxNearestMembers = 5;

    private static async Task<Result<ISymbol>> Referenced(
        LoadedWorkspace workspace,
        SymbolQuery query,
        Result<ISymbol> source,
        bool referenced,
        CancellationToken cancellationToken)
    {
        if (!referenced || source.Error is not { Code: TerseErrorCode.SymbolNotFound } || query.Member is not { Length: > 0 } name)
            return source;

        var matches = await MetadataSearch.FindAsync(workspace, name, 2, cancellationToken).ConfigureAwait(false);

        return matches.Found.Count is 1 && Qualifies(matches.Found[0], query.ContainingType)
            ? Result.Ok<ISymbol>(matches.Found[0])
            : source;
    }

    private static bool Qualifies(INamedTypeSymbol type, string? qualifier) =>
        qualifier is not { Length: > 0 } wanted
        || type.ContainingNamespace?.ToDisplayString() is { } space
        && (string.Equals(space, wanted, StringComparison.Ordinal)
            || space.EndsWith("." + wanted, StringComparison.Ordinal));

    private const int SearchCap = 512;

    private static ISymbol[] Exactly(IReadOnlyList<ISymbol> found, string member) =>
        [.. found.Where(symbol => string.Equals(symbol.Name, member, StringComparison.Ordinal))];

    private static bool Saturated(IReadOnlyList<ISymbol> found, ISymbol[] named) =>
        named.Length > NameCap || (named.Length is 0 && found.Count > NameCap);

    private static async Task<Result<ISymbol>?> FallbackAsync(
        LoadedWorkspace workspace,
        string text,
        SymbolQuery query,
        bool saturated,
        CancellationToken cancellationToken)
    {
        if (await ByContainerAsync(workspace, text, query, cancellationToken).ConfigureAwait(false) is { } contained)
            return contained;

        if (!saturated)
            return null;

        return await QualifiedTypeAsync(workspace, text, query, cancellationToken).ConfigureAwait(false) is { } type
            ? Result.Ok(type)
            : Result.Fail<ISymbol>(Errors.SaturatedName(text, NameCap));
    }

    private static async Task<ISymbol?> QualifiedTypeAsync(LoadedWorkspace workspace, string text, SymbolQuery query, CancellationToken cancellationToken)
    {
        if (query is not { ContainingType.Length: > 0, Parameters: null })
            return null;

        var found = await FindAllAsync(workspace, "T:" + text.Trim(), cancellationToken).ConfigureAwait(false);

        return found.DistinctBy(Describe, StringComparer.Ordinal).ToArray() is [var only] ? only : null;
    }

    private static Result<ISymbol> Selected(string text, ISymbol[] matches, IReadOnlyList<ISymbol> found, bool typesOnly)
    {
        if (!typesOnly)
            return Chosen(text, matches, found);

        var types = matches.Where(symbol => symbol is INamedTypeSymbol).ToArray();

        return OnlyTypes(text, types, matches.Length - types.Length) ?? Chosen(text, types, found);
    }

    public static Task<SymbolResolution> ResolveNotedAsync(
        LoadedWorkspace workspace,
        string symbolId,
        string? path,
        CancellationToken cancellationToken,
        bool typesOnly = false,
        bool referenced = false)
    {
        var request = new NameRequest(SymbolReference.Unescaped(symbolId), path, typesOnly, referenced);

        return referenced
            ? ReferencedTypeMemo.OfAsync(workspace, request, () => RequestedAsync(workspace, request, cancellationToken))
            : RequestedAsync(workspace, request, cancellationToken);
    }

    private static async Task<SymbolResolution> RequestedAsync(LoadedWorkspace workspace, NameRequest request, CancellationToken cancellationToken)
    {
        var (requested, path, typesOnly, referenced) = request;

        if (SymbolReference.IsDocumentationId(requested))
            return await ByIdAsync(workspace, requested, cancellationToken).ConfigureAwait(false);

        if (path is not { Length: > 0 } scope)
            return new(await ByNameAsync(workspace, requested, typesOnly, referenced, cancellationToken).ConfigureAwait(false), false);

        return new(
            Typed(await InFileAsync(workspace, requested, scope, cancellationToken).ConfigureAwait(false), typesOnly)
                ?? await ByNameAsync(workspace, requested, typesOnly, referenced, cancellationToken).ConfigureAwait(false),
            false);
    }

    private const int MaxOverloadsRead = 5;

    public static async Task<IReadOnlyList<ISymbol>> OverloadsAsync(
        LoadedWorkspace workspace,
        string symbolId,
        string? path,
        CancellationToken cancellationToken)
    {
        var scoped = await NamedCandidatesAsync(workspace, symbolId, path, cancellationToken).ConfigureAwait(false);

        return OverloadsOfOneName(scoped) ? scoped : [];
    }

    private static ISymbol[] InDocument(LoadedWorkspace workspace, ISymbol[] matches, string? path)
    {
        if (path is not { Length: > 0 } || DocumentLookup.Find(workspace, path) is not { } document)
            return matches;

        ISymbol[] declared = [.. matches.Where(symbol => DeclaredIn(symbol, document.FilePath))];

        return declared.Length is 0 ? matches : declared;
    }

    private static bool OverloadsOfOneName(ISymbol[] matches) =>
        matches.Length is >= 2 and <= MaxOverloadsRead
        && matches[0].ContainingType is { } owner
        && Array.TrueForAll(matches, symbol => IsOverloadOf(symbol, matches[0], owner));

    private static async Task<ISymbol?> FromNameAsync(LoadedWorkspace workspace, string requested, CancellationToken cancellationToken) =>
            await NamedAsync(workspace, requested, SymbolReference.AsName(requested), cancellationToken).ConfigureAwait(false)
                ?? await NamedAsync(workspace, requested, SymbolReference.AsOverloadFreeName(requested), cancellationToken).ConfigureAwait(false);

    private static bool SameKind(char kind, ISymbol symbol) =>
        (kind, symbol) is ('M', IMethodSymbol) or ('T', INamedTypeSymbol) or ('P', IPropertySymbol) or ('F', IFieldSymbol) or ('E', IEventSymbol);

    public readonly record struct SymbolResolution(Result<ISymbol> Symbol, bool FromName)
    {
        public string? Note => FromName && Symbol is { IsOk: true, Value: { } symbol }
            ? "resolved from name: " + SymbolId.From(symbol).Value
            : null;
    }

    private static async Task<ISymbol?> NamedAsync(LoadedWorkspace workspace, string requested, string? name, CancellationToken cancellationToken)
    {
        if (name is null)
            return null;

        var found = await ByNameAsync(workspace, name, typesOnly: false, referenced: false, cancellationToken).ConfigureAwait(false);

        return found is { IsOk: true, Value: { } symbol } && SameKind(requested[0], symbol) ? symbol : null;
    }

    private const int NearestPool = 25;
    private const int NearestShown = 5;

    private static ReadOnlySpan<char> Signature(string symbolId)
    {
        var text = symbolId.AsSpan();
        var withoutPrefix = text.Length > 2 && text[1] is ':' ? text[2..] : text;

        return withoutPrefix.IndexOf('(') is var open and >= 0 ? withoutPrefix[..open] : withoutPrefix;
    }

    private static string Container(string symbolId)
    {
        var signature = Signature(symbolId);
        var separator = signature.LastIndexOf('.');

        return separator < 0 ? string.Empty : new string(signature[..separator]);
    }

    private static async Task<IEnumerable<ISymbol>> FamilyMembersAsync(LoadedWorkspace workspace, string container, string name, CancellationToken cancellationToken)
    {
        if (container.Length is 0)
            return [];

        var types = await FindAllAsync(workspace, "T:" + container, cancellationToken).ConfigureAwait(false);

        if (types.OfType<INamedTypeSymbol>().FirstOrDefault() is not { } type)
            return [];

        var family = await FamilyAsync(workspace, type, cancellationToken).ConfigureAwait(false);

        return family.SelectMany(member => member.GetMembers(name)).Where(member => member.Locations.Any(location => location.IsInSource));
    }

    private static async Task<IReadOnlyList<INamedTypeSymbol>> FamilyAsync(LoadedWorkspace workspace, INamedTypeSymbol type, CancellationToken cancellationToken)
    {
        var related = new List<INamedTypeSymbol> { type };

        for (var ancestor = type.BaseType; ancestor is not null; ancestor = ancestor.BaseType)
            related.Add(ancestor);

        related.AddRange(type.AllInterfaces);
        related.AddRange(type.TypeKind is TypeKind.Interface
            ? await SymbolFinder.FindImplementationsAsync(type, workspace.Solution, cancellationToken: cancellationToken).ConfigureAwait(false)
            : await SymbolFinder.FindDerivedClassesAsync(type, workspace.Solution, cancellationToken: cancellationToken).ConfigureAwait(false));

        return related;
    }

    private static int SharedNamespace(ISymbol symbol, string container) =>
            symbol.ContainingNamespace is { IsGlobalNamespace: false } space
                ? Enclosing(space.ToDisplayString(), container)
                : 0;

    private static int Enclosing(string space, string container) =>
            container.StartsWith(space, StringComparison.Ordinal) && (container.Length == space.Length || container[space.Length] is '.')
                ? space.Length
                : 0;

    private static bool IsOverloadOf(ISymbol symbol, ISymbol first, INamedTypeSymbol owner) =>
        symbol.Kind == first.Kind
        && string.Equals(symbol.Name, first.Name, StringComparison.Ordinal)
        && SymbolEqualityComparer.Default.Equals(symbol.ContainingType, owner);

    private static IEnumerable<ISymbol> Spelled(INamedTypeSymbol type, string member)
    {
        var declared = MetadataNames(type, member).SelectMany(name => type.GetMembers(name)).ToArray();

        return declared.Length > 0
            ? declared
            : type.GetMembers().Where(symbol => IsExplicitImplementation(symbol) && ExplicitlyNamed(symbol, member));
    }

    private static bool ExplicitlyNamed(ISymbol symbol, string member) =>
        string.Equals(SimpleName(symbol), member, StringComparison.Ordinal)
        || string.Equals(symbol.Name, member.Replace('#', '.'), StringComparison.Ordinal);

    private static async Task<ISymbol[]> ExplicitInFileAsync(Document document, SymbolQuery query, CancellationToken cancellationToken)
    {
        if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root
            || await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model)
        {
            return [];
        }

        return [.. root.DescendantNodes()
        .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax>()
        .Select(declaration => model.GetDeclaredSymbol(declaration, cancellationToken))
        .OfType<INamedTypeSymbol>()
        .SelectMany(type => type.GetMembers().Where(symbol => IsExplicitImplementation(symbol) && ExplicitlyNamed(symbol, query.Member)))
        .Where(symbol => SymbolReference.Matches(symbol, query))
        .DistinctBy(Describe, StringComparer.Ordinal)];
    }

    private static string[] MetadataNames(INamedTypeSymbol type, string member) => member switch
    {
        _ when string.Equals(member, type.Name, StringComparison.Ordinal) => [WellKnownMemberNames.InstanceConstructorName],
        ['~', .. var rest] when string.Equals(rest, type.Name, StringComparison.Ordinal) => [WellKnownMemberNames.DestructorName],
        _ when member.StartsWith(OperatorKeyword, StringComparison.Ordinal) && OperatorNames.TryGetValue(member[OperatorKeyword.Length..].Trim(), out var names) => names,
        _ => [member],
    };

    private const string OperatorKeyword = "operator ";
    private static readonly FrozenDictionary<string, string[]> OperatorNames = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["+"] = [WellKnownMemberNames.AdditionOperatorName, WellKnownMemberNames.UnaryPlusOperatorName],
        ["-"] = [WellKnownMemberNames.SubtractionOperatorName, WellKnownMemberNames.UnaryNegationOperatorName],
        ["*"] = [WellKnownMemberNames.MultiplyOperatorName],
        ["/"] = [WellKnownMemberNames.DivisionOperatorName],
        ["%"] = [WellKnownMemberNames.ModulusOperatorName],
        ["&"] = [WellKnownMemberNames.BitwiseAndOperatorName],
        ["|"] = [WellKnownMemberNames.BitwiseOrOperatorName],
        ["^"] = [WellKnownMemberNames.ExclusiveOrOperatorName],
        ["<<"] = [WellKnownMemberNames.LeftShiftOperatorName],
        [">>"] = [WellKnownMemberNames.RightShiftOperatorName],
        [">>>"] = [WellKnownMemberNames.UnsignedRightShiftOperatorName],
        ["=="] = [WellKnownMemberNames.EqualityOperatorName],
        ["!="] = [WellKnownMemberNames.InequalityOperatorName],
        ["<"] = [WellKnownMemberNames.LessThanOperatorName],
        [">"] = [WellKnownMemberNames.GreaterThanOperatorName],
        ["<="] = [WellKnownMemberNames.LessThanOrEqualOperatorName],
        [">="] = [WellKnownMemberNames.GreaterThanOrEqualOperatorName],
        ["!"] = [WellKnownMemberNames.LogicalNotOperatorName],
        ["~"] = [WellKnownMemberNames.OnesComplementOperatorName],
        ["++"] = [WellKnownMemberNames.IncrementOperatorName],
        ["--"] = [WellKnownMemberNames.DecrementOperatorName],
        ["true"] = [WellKnownMemberNames.TrueOperatorName],
        ["false"] = [WellKnownMemberNames.FalseOperatorName],
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static bool IsExplicitImplementation(ISymbol symbol) => symbol switch
    {
        IMethodSymbol method => method.ExplicitInterfaceImplementations.Length > 0,
        IPropertySymbol property => property.ExplicitInterfaceImplementations.Length > 0,
        IEventSymbol @event => @event.ExplicitInterfaceImplementations.Length > 0,
        _ => false,
    };

    private static bool Listable(ISymbol symbol) => symbol.CanBeReferencedByName || IsWrittenConstructor(symbol) || IsExplicitMember(symbol);

    private static string SimpleName(ISymbol symbol) => symbol switch
    {
        IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor } => symbol.ContainingType.Name,
        _ when IsExplicitImplementation(symbol) => symbol.Name[(symbol.Name.LastIndexOf('.') + 1)..],
        _ => symbol.Name,
    };

    private static bool Overlaps(string name, string member) =>
        name.Contains(member, StringComparison.OrdinalIgnoreCase) || member.Contains(name, StringComparison.OrdinalIgnoreCase);

    private static bool IsWrittenConstructor(ISymbol symbol) =>
        symbol is IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor, IsImplicitlyDeclared: false };

    private static bool IsExplicitMember(ISymbol symbol) => symbol is not IMethodSymbol { AssociatedSymbol: not null } && IsExplicitImplementation(symbol);

    private static async Task<ISymbol[]> NamedCandidatesAsync(
        LoadedWorkspace workspace,
        string symbolId,
        string? path,
        CancellationToken cancellationToken)
    {
        var requested = SymbolReference.Unescaped(symbolId);

        if (SymbolReference.IsDocumentationId(requested) || SymbolReference.Parse(requested) is not { } query)
            return [];

        if (await WrittenAsync(workspace, query, cancellationToken).ConfigureAwait(false) is { Symbols.Length: > 0 } written)
            return InDocument(workspace, written.Symbols, path);

        var found = (await SymbolSearch.FindAsync(workspace, query.Member, null, null, SearchCap, cancellationToken).ConfigureAwait(false)).Ranked;
        var named = Exactly(found, query.Member);

        return Saturated(found, named)
            ? []
            : InDocument(workspace, [.. named.Where(symbol => SymbolReference.Matches(symbol, query)).DistinctBy(Describe, StringComparer.Ordinal)], path);
    }

    public static async Task<IReadOnlyList<ISymbol>> TypesOfOneNameAsync(
        LoadedWorkspace workspace,
        string symbolId,
        string? path,
        CancellationToken cancellationToken)
    {
        var scoped = await NamedCandidatesAsync(workspace, symbolId, path, cancellationToken).ConfigureAwait(false);

        return scoped.Length is >= 2 and <= MaxTypesRead && Array.TrueForAll(scoped, symbol => symbol is INamedTypeSymbol) ? scoped : [];
    }

    private const int MaxTypesRead = 3;
}

using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed record AskedProjects(DeclarationSearch Search, Project[] Projects, LocatedMatches[] Located, SymbolSearchRequest Request)
{
    public required NamedDocuments Documents { get; init; }

    public IEnumerable<Project> Matched => Projects.Where((_, index) => Located[index].IsMatched);

    public bool AreCovered => Array.TrueForAll(Projects, Search.Covers);
}

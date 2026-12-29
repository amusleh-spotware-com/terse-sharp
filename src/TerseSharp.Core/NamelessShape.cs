using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal readonly record struct NamelessShape(string Token, int Least, int Most)
{
    public const string Indexer = "[...]";
    public const string Creation = "new(...)";
    public const string Base = "base(...)";
    public const string This = "this(...)";

    public static NamelessShape[] Declared(ISymbol symbol) => symbol is IMethodSymbol or IPropertySymbol { IsIndexer: true }
        ? [.. symbol.DeclaringSyntaxReferences.Select(static reference => Read(reference.GetSyntax())).OfType<NamelessShape>()]
        : [];

    public static NamelessShape? Read(SyntaxNode declaration) => declaration switch
    {
        IndexerDeclarationSyntax indexer => Called(Indexer, indexer.ParameterList),
        ConstructorDeclarationSyntax constructor => Called(Creation, constructor.ParameterList),
        TypeDeclarationSyntax { ParameterList: { } parameters } => Called(Creation, parameters),
        OperatorDeclarationSyntax declared => Applied(declared),
        _ => null,
    };

    public bool Fits(InactiveName use) => use.Arguments >= Least && use.Arguments <= Most && Spells(use.Name);

    private bool Spells(string written) => Token is Creation
        ? written is Creation or Base or This
        : string.Equals(written, Token, StringComparison.Ordinal) || IsCompound(written) || (Token, written) is ("&", "&&") or ("|", "||");

    private bool IsCompound(string written) =>
        Token is not ("<" or ">") && written.EndsWith('=') && written.AsSpan(0, written.Length - 1).SequenceEqual(Token);

    private static NamelessShape Called(string token, BaseParameterListSyntax parameters) => new(
        token,
        parameters.Parameters.Count(static parameter => parameter.Default is null && !IsOpen(parameter)),
        parameters.Parameters.Any(IsOpen) ? int.MaxValue : parameters.Parameters.Count);

    private static bool IsOpen(ParameterSyntax parameter) => parameter.Modifiers.Any(SyntaxKind.ParamsKeyword);

    private static NamelessShape Applied(OperatorDeclarationSyntax declared)
    {
        var operands = declared.ParameterList.Parameters.Count + (declared.Modifiers.Any(SyntaxKind.StaticKeyword) ? 0 : 1);

        return new(declared.OperatorToken.ValueText, operands, operands);
    }
}

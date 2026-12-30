using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal static class GeneratorPrompt
{
    private const string WindowsForms = "System.Windows.Forms.Analyzers.CSharp";

    private static readonly string[] Attributes =
    [
        "GeneratedRegex", "JsonSerializable", "LibraryImport", "JSImport", "JSExport",
        "GeneratedComInterface", "GeneratedComClass", "LoggerMessage", "OptionsValidator",
    ];

    private static readonly FrozenSet<string> Spelled =
        Attributes.Concat(Attributes.Select(static name => name + "Attribute")).ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> Assemblies = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "System.Text.RegularExpressions.Generator",
        "System.Text.Json.SourceGeneration",
        "Microsoft.Interop.LibraryImportGenerator",
        "Microsoft.Interop.JavaScript.JSImportGenerator",
        "Microsoft.Interop.ComInterfaceGenerator",
        "Microsoft.Extensions.Logging.Generators",
        "Microsoft.Extensions.Options.SourceGeneration");

    public static string[] Words { get; } = [.. Spelled];

    public static bool Marks(SyntaxNode node) => node switch
    {
        MemberDeclarationSyntax { AttributeLists: { Count: > 0 } lists } => lists.Any(static list => list.Attributes.Any(static attribute => Names(attribute.Name))),
        UsingDirectiveSyntax { Alias: not null } directive => Names(directive.NamespaceOrType),
        _ => false,
    };

    public static bool Awaited(Project project, AnalyzerReference reference) => Path.GetFileNameWithoutExtension(reference.FullPath) switch
    {
        null => false,
        WindowsForms => project.CompilationOptions?.OutputKind is OutputKind.DynamicallyLinkedLibrary,
        var name => Assemblies.Contains(name),
    };

    private static bool Names(SyntaxNode name) => Spelled.Contains(name.GetLastToken().ValueText);
}

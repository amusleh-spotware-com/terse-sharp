using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

internal sealed record CodeRuleProbe(PolicyRule Rule)
{
    private static readonly ImmutableArray<MetadataReference> Framework =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(System.IO.Path.PathSeparator)
            .Where(static path => System.IO.Path.GetFileName(path) is "mscorlib.dll" or "netstandard.dll" || System.IO.Path.GetFileName(path).StartsWith("System.", StringComparison.Ordinal))
            .Select(static path => MetadataReference.CreateFromFile(path)),
    ];

    public LanguageVersion Language { get; init; } = LanguageVersion.Preview;

    public ImmutableArray<string> Others { get; init; } = [];

    public string Policy { get; init; } = """{"policy":{}}""";

    public string Path { get; init; } = "Sample.cs";

    public Project? Project { get; init; }

    public ImmutableArray<MetadataReference> References { get; init; } = Framework;

    public IReadOnlyList<PolicyFinding> Findings(string source)
    {
        var options = Only();
        var parse = new CSharpParseOptions(Language);
        var tree = CSharpSyntaxTree.ParseText(source, parse, Path, cancellationToken: TestContext.Current.CancellationToken);
        var compilation = Compilation(tree, parse);
        var root = tree.GetRoot(TestContext.Current.CancellationToken);

        if (!CodeRuleScan.NeedsModel(root, options, Path))
            return CodeRuleScan.Findings(root, new RuleContext(options, null) { Path = Path }, null);

        return Reported(root, new RuleContext(options, compilation.GetSemanticModel(tree)) { Path = Path, Project = Project, Compilations = [compilation] });
    }

    public string[] Measured(string source) => [.. Findings(source).Select(static finding => finding.Measured)];

    public string[] Errors(string source)
    {
        var parse = new CSharpParseOptions(Language);
        var tree = CSharpSyntaxTree.ParseText(source, parse, Path, cancellationToken: TestContext.Current.CancellationToken);

        return [.. Compilation(tree, parse).GetDiagnostics(TestContext.Current.CancellationToken).Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error).Select(static diagnostic => diagnostic.ToString())];
    }

    private static IReadOnlyList<PolicyFinding> Reported(SyntaxNode root, RuleContext context)
    {
        var findings = CodeRuleScan.Findings(root, context, null);

        Assert.Empty(context.Notes);

        return findings;
    }

    private CSharpCompilation Compilation(SyntaxTree tree, CSharpParseOptions parse) => CSharpCompilation.Create(
        "probe-" + Language,
        [tree, .. Others.Select((other, index) => CSharpSyntaxTree.ParseText(other, parse, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Other{index}.cs")))],
        References,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable));

    private PolicyOptions Only()
    {
        var parsed = PolicySettings.Parse(Policy);

        Assert.Empty(parsed.Ignored);

        return parsed with
        {
            Rules = PolicyRules.All.ToFrozenDictionary(
                static info => info.Rule,
                info => new PolicyLimit(info.Rule == Rule ? Raised(parsed.Limit(Rule).Action) : PolicyAction.Off, info.Default)),
        };
    }

    private static PolicyAction Raised(PolicyAction action) => action is PolicyAction.Off ? PolicyAction.Warn : action;
}

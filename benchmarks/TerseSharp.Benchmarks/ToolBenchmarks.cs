using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;
using TerseSharp.Core;
using TerseSharp.Server;
using TerseSharp.Server.Tools;

namespace TerseSharp.Benchmarks;

public class ToolBenchmarks
{
    private const string Path = "src/Part9/Order42Service.cs";
    private const string PathBefore = "src/Part8/Order42Service.cs";
    private const string Type = "Part9.Order42Service";
    private const string UsedMethod = Type + ".Total";

    private ServiceProvider provider = null!;
    private FileTools files = null!;
    private NavigationTools navigation = null!;
    private EditTools edits = null!;
    private AnalysisTools analysis = null!;

    [GlobalSetup]
    public async Task OpenAsync()
    {
        var registry = new WorkspaceRegistry(1, watch: true);

        provider = new ServiceCollection()
            .AddSingleton(_ => new ToolContext(registry, readOnly: false))
            .AddToolSingletons()
            .AddSingleton<FileTools>()
            .AddSingleton<NavigationTools>()
            .AddSingleton<EditTools>()
            .AddSingleton<AnalysisTools>()
            .BuildServiceProvider();

        files = provider.GetRequiredService<FileTools>();
        navigation = provider.GetRequiredService<NavigationTools>();
        edits = provider.GetRequiredService<EditTools>();
        analysis = provider.GetRequiredService<AnalysisTools>();

        await registry.LoadAsync(await BenchmarkSolution.PathAsync(CancellationToken.None).ConfigureAwait(false), CancellationToken.None).ConfigureAwait(false);
        await FindUsages().ConfigureAwait(false);
    }

    [GlobalCleanup]
    public void Close() => provider.Dispose();

    [Benchmark]
    public Task<string> ReadTextRange() => AnsweredAsync(files.ReadText(path: Path, lines: "1-40"));

    [Benchmark]
    public Task<string> GetFileOutline() => AnsweredAsync(navigation.GetFileOutline(path: Path));

    [Benchmark]
    public Task<string> FindFilesByGlob() => AnsweredAsync(files.FindFiles(glob: "**/*42Service*.cs"));

    [Benchmark]
    public Task<string> FindFilesByName() => AnsweredAsync(files.FindFiles(name: "order42"));

    [Benchmark]
    public Task<string> SearchText() => AnsweredAsync(files.SearchText(query: "Order42Service.Total(", maxResults: 50));

    [Benchmark]
    public Task<string> SearchTextAbsent() => AnsweredAsync(files.SearchText(query: "no such text anywhere"));

    [Benchmark]
    public Task<string> SearchRegex() => AnsweredAsync(files.SearchRegex(query: @"class \w+42Service\b", glob: "**/*.cs", maxResults: 50));

    [Benchmark]
    public Task<string> SearchSymbols() => AnsweredAsync(navigation.SearchSymbols(query: "Order42Service"));

    [Benchmark]
    public Task<string> GetSymbolSourceByName() => AnsweredAsync(navigation.GetSymbolSource(symbolId: Type + ".Accept"));

    [Benchmark]
    public Task<string> FindUsages() => AnsweredAsync(navigation.FindUsages(symbolId: UsedMethod));

    [Benchmark]
    public Task<string> EditTextInABody() => AnsweredAsync(files.EditText(edits: [Edited(Path)], dryRun: true, allowPolicy: true));

    [Benchmark]
    public Task<string> EditTextInTwoProjects() => AnsweredAsync(files.EditText(edits: [Edited(Path), Edited(PathBefore)], dryRun: true, allowPolicy: true));

    [Benchmark]
    public Task<string> RenameUsedMethod() => AnsweredAsync(edits.RenameSymbol(symbolId: UsedMethod, newName: "Summed", dryRun: true, allowPolicy: true));

    [Benchmark]
    public Task<string> GetSymbol() => AnsweredAsync(navigation.GetSymbol(symbolId: UsedMethod));

    [Benchmark]
    public Task<string> AddPrivateMember() => AnsweredAsync(edits.AddMember(typeSymbolId: Type, declaration: "private static int Counted() => 1;", dryRun: true, allowPolicy: true));

    [Benchmark]
    public Task<string> AddPublicMember() => AnsweredAsync(edits.AddMember(typeSymbolId: Type, declaration: "public static int Shown() => 1;", dryRun: true, allowPolicy: true));

    [Benchmark]
    public Task<string> ReplaceSymbolBody() => AnsweredAsync(edits.ReplaceSymbolBody(symbolId: Type + ".Accept", body: "=> order", dryRun: true, allowPolicy: true));

    [Benchmark]
    public Task<string> AnalyzeOneFile() => AnsweredAsync(analysis.Analyze(path: Path, sinceLast: true));

    private static FileService.TextEdit Edited(string path) => new(OldText: "return submitted;", NewText: "return submitted + 0;", Path: path);

    private static async Task<string> AnsweredAsync(Task<string> call)
    {
        var answer = await call.ConfigureAwait(false);

        return answer.StartsWith("ERROR", StringComparison.Ordinal) ? throw new InvalidOperationException(answer) : answer;
    }
}

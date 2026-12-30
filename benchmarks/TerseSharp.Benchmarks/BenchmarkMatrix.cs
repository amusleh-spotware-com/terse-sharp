using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Environments;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Toolchains.NetCoreApp;

namespace TerseSharp.Benchmarks;

internal static class BenchmarkMatrix
{
    private const string Baseline = "TERSE_BENCH_BASELINE";
    private const string Versions = "TERSE_BENCH_DOTNETS";

    private static readonly Job Measured = Job.Default.WithWarmupCount(2).WithIterationCount(8);

    public static IConfig Create()
    {
        Job[] jobs = [.. Builds(Environment.GetEnvironmentVariable(Baseline)), .. Runtimes(Environment.GetEnvironmentVariable(Versions))];

        return DefaultConfig.Instance
            .AddDiagnoser(MemoryDiagnoser.Default)
            .WithOptions(ConfigOptions.DisableOptimizationsValidator)
            .AddJob(jobs);
    }

    private static Job[] Builds(string? folder) => folder is { Length: > 0 }
        ? [Measured.WithMsBuildArguments("/p:BaselineFolder=" + folder).WithId("before").AsBaseline(), Measured.WithId("now")]
        : [Measured.WithId("now")];

    private static IEnumerable<Job> Runtimes(string? versions) => (versions ?? string.Empty)
        .Split(';', StringSplitOptions.RemoveEmptyEntries)
        .Select(static entry => entry.Split('=', 2))
        .Where(static entry => entry is [_, _])
        .Select(static entry => Measured.WithId(entry[0]).WithToolchain(Dotnet(entry[1])));

    private static CsProjCoreToolchain Dotnet(string path) =>
        CsProjCoreToolchain.From(CoreRuntime.Core11_0, new NetCoreAppSettings { CliPath = new FileInfo(path) });
}

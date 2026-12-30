using BenchmarkDotNet.Running;
using TerseSharp.Benchmarks;

BenchmarkSwitcher.FromAssembly(typeof(ToolBenchmarks).Assembly).Run(args, BenchmarkMatrix.Create());

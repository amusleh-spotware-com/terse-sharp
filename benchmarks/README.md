# Benchmarks

Measure before and after every change to code that runs during a tool call. Figures go into the commit or pull request.

| Question | Use |
|---|---|
| How fast is a tool on a real solution, first call and later ones? | `bench.py` |
| Is one tool or method faster, and does it allocate less? On which SDK? | `TerseSharp.Benchmarks` (BenchmarkDotNet) |
| Did a change make a common tool allocate more? | `AllocationBudgetE2ETests`, runs with the test suite |
| Does a call cost more only because the solution is bigger? | `SolutionGrowthE2ETests`: the same calls on 40 and on 600 files |
| Is this commit slower than the last release? | the `performance` job of CI: both builds, one machine, `bench.py --compare --limit` |

## bench.py

Starts a real server, calls it over MCP and prints time and allocations per step. It never writes to the solution.

```bash
dotnet publish src/TerseSharp.Server -c Release -o <folder>
python benchmarks/bench.py --terse <folder> --solution App.sln --scenario benchmarks/budgets.json --out new.json
python benchmarks/bench.py --compare base.json new.json
```

`--config <.terse.json>` measures under that file's policy, which is part of what an edit costs: add your own for the edit tools.

The steps of `budgets.json` name files of `fixtures/FixtureSolution`. For another solution, write a file of the same shape and
keep it private when the solution is.

## TerseSharp.Benchmarks

Calls the tools in process on a generated solution of 20 projects and 2,000 files. Run it alone: anything else on the machine moves the times.
On Windows the change journal proves that no file changed. On Linux and macOS about 15 ms of every symbol tool there is the check of all 2,000 write times.

```bash
dotnet run -c Release --project benchmarks/TerseSharp.Benchmarks -- --filter "*SearchText*"
```

- **Before and after**: publish the old commit with `-p:PublishReadyToRun=false` and set `TERSE_BENCH_BASELINE` to that folder.
- **Several SDKs**: set `TERSE_BENCH_DOTNETS` to `name=path/to/dotnet`, separated by `;`.
- Try with `--job Dry` first.

## budgets.json

One step per common tool. `budgetKb` is what one warm call may allocate on the fixture: 1.3 times the measured figure.
Lower it when a tool gets better.
Raise it only with the reason in the changelog.

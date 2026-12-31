# M4b - The performance pass: from what sessions call to budgets, policies and faster tools

The goal: the tools people really use get faster and allocate less in every release, and code that would undo it cannot land.
`scripts/perf.py <weeks>` is the instrument. It reads the server's own log (`~/.terse/calls`), so its times are the server's,
without the model gap and without the client. Its KB are what the whole process allocated during the call: calls that ran
together, or beside a load, count each other's, so trust the p50 and not the p90. Read all of it, then answer the five questions in order.

## 1. Which tools cost the most?

Take the top **five** by total time and the top **five** by total allocation, without the ones marked `child`. A tool can be
fast per call and still be first: rank by total, never by p50. For each write one line: calls, p50, p90, p99, KB per call.

| Shape in the scan | Usual cause | First look |
|---|---|---|
| p99 far over p50 (`COLD PATHS`) | first call after a load: compilations, analyzers, an index | what realizes it, and whether the load can do it in the background |
| p50 grows with the solution | a walk over every document, project or symbol | an index or cache keyed by the document version |
| high KB, low time | text copied to be looked at, a list built to be counted, a string per line | `[copyToLook]` and `[linqWaste]` sites on the path |
| `SLOWER` between two versions | a regression, or only a bigger solution that week | `bench.py` with both versions on one solution, then the commits between the two tags |

## 2. Can it be reproduced?

No row without a reproduction. Release build, `TERSE_HOME` in the scratch folder, one run at a time:

```bash
python benchmarks/bench.py --terse <publish folder> --solution <a large .sln on this machine> --scenario <steps>.json --out base.json
```

An edit tool is measured with `--config ~/.terse.json` too: a policy with many analyzers can cost more than the edit.

The solution stays private: a row says `161 projects, 36 000 documents`, never its name. For one method,
`benchmarks/TerseSharp.Benchmarks` measures it with BenchmarkDotNet, against an older build and on several SDKs
(`benchmarks/README.md`).

## 3. Where do the time and the bytes go?

A CPU sample and an allocation sample of that one step (`dotnet-trace`, or a counter around the suspected span). Name the
three dearest frames with their share. "Roslyn is slow" is not a finding: say which call, how often, and why it is needed.

## 4. Which policy would have stopped it?

Every `slow code the agent wrote` class of section C, and every cause found in question 3, is matched to a rule:

| Case | Action in this run |
|---|---|
| a rule of the `performance` or `strings` group covers it and is only `warn` | a row: raise it, with the number of hits and of false hits on this repository (`analyze ids=<rule>`) |
| the rule was overridden with `allowPolicy` | open two of those edits: a false hit is a row on the rule, a real one a row on its action |
| an analyzer covers it but is not in the `performance` group | a row naming the id (`CA18xx`), after `analyze ids=` shows it is quiet on good code |
| nothing covers it, and one file's syntax decides it | a `[metric]` finding: `research.md` M7.4 builds it in this run |
| nothing covers it and it needs a profile | a budget, question 5 |

A rule that fired in the window and never changed an edit is a row too: it costs every answer and teaches nothing.

## 5. Do the budgets still match what is used?

`benchmarks/budgets.json` holds one step per tool that matters, with the KB one warm call may allocate on the fixture.
`AllocationBudgetE2ETests` enforces it. This run keeps it true, and these are changes it may make and commit:

- `ADD <tool>`: add a step for it. Measure with `bench.py --scenario benchmarks/budgets.json` and set the budget to 1.3 times the figure.
- **Tighten** a budget that is over twice what the tool now allocates. Never raise one here: a higher figure is a regression, and
  a regression is a row.
- A budgeted tool with no call for a whole month stays, and goes to the report.

Run `run_tests test=AllocationBudgetE2ETests` before the commit.

## What a row looks like

`[speed]` for time and `[perf]` for bytes; tool, solution size, before figure, the dear frame, the target (**5x** or the profile
from question 3 that says why not), and the step that will show it: `bench.py --only <step>`. One row per cause, not per tool.

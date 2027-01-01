# M4c - New APIs: find them, prove them, ship them

Every run looks for APIs that make the tools faster or lighter, tries the best ones on the tools people really use, and ships
what a measurement proves. This phase is **mandatory**: a run without it is degraded, and "nothing new came out" is an answer
only with the list of what was read.

An API here is anything the server can call: .NET and the C# compiler, Roslyn, the MCP SDK, MSBuild, git, and the operating
system. The largest gain so far (every semantic tool 10 to 140 times faster on Windows) came from an NTFS call that is as old as
Windows 8, not from a new .NET release. So search from the cost, not only from the release notes.

## 1. Two directions, both every run

**From the cost.** Take the dear frames of M4b question 3. For each one ask, in this order:

1. Can the work be skipped because something **proves** that nothing changed? (a change feed, a version, an identity)
2. Can the work be done for the part that changed instead of the whole? (one file, one method, one project)
3. Can several steps share one result? (one semantic model, one compilation, one process, one walk)
4. Is there an API that does the same without the allocation?

**From the news.** Read what appeared since the version in the table of section 5, and match each item to a place in `src`:

| Source | What to read |
|---|---|
| .NET | "Performance Improvements in .NET N", `dotnet/core` `release-notes/N.0/` API diffs and preview notes, the servicing notes of the SDK in `global.json` |
| C# | the "what's new" page of the language version, and the analyzers the SDK added (`CA18xx`, `IDE0xxx`) |
| Roslyn | `PublicAPI.Unshipped.txt` and `PublicAPI.Shipped.txt` between the pinned version and the newest one; what its own IDE features call internally |
| MCP SDK, BenchmarkDotNet, MSBuild | release notes since the versions in `Directory.Packages.props` |
| git | release notes since the version most users have |
| Windows, Linux, macOS | file system change feeds, batched `stat` calls, process and memory queries |

Launch this as **one public-web subagent beside those of M7**, in the first message of the run. Its brief names the versions and the
questions, never a path or a number of a transcript. It returns: the API, the version that has it, a primary source, and what it replaces.

## 2. Prove that it exists here

`get_type_outline <type> contains=<member>` answers from the metadata of the referenced assembly. An API that does not answer there is
not proposed. Then `search_regex` lists the places in `src` it would replace, and M4b says how much of the real time runs through them.

## 3. Try it on the dearest tool first

Work on a copy (`git worktree add`), one candidate at a time:

1. **Baseline** from the unchanged build: `bench.py` on a real solution for the tool, with `--config ~/.terse.json` for an edit tool, because
   the policy is part of what an edit costs. BenchmarkDotNet for one method.
2. **Try**, measure the same two again.
3. **Compare the answers** of both builds, byte for byte, over more calls than the scenario has. A faster wrong answer is a defect.
4. **Say what it proves and what it cannot.** A cache or a skipped check needs its inputs written down, a test for each input that
   changes, and the old way as the fallback where the proof is missing.

## 4. Ship, log or refute

| Result | Action in this run |
|---|---|
| at least 1.3 times faster, or 20% lighter, on a tool of M4b, and the change stays under about 300 lines | **ship it**: the whole definition of done in `CLAUDE.md`, the review included, the budget lowered, the figures in the commit body |
| the same gain, but a larger change or an open decision | a row with the prototype's figures and what is left |
| no gain, or a cost elsewhere | a line in section 5, with the version, so nobody tries it again before that version changes |
| the old form is still written by agents | a policy: `performance.md` question 4, and the replaced call in `bans.apis` or a rule when one file's syntax decides it |

At least **three** candidates are tried in every run, and at least one of them is not from a .NET release.

## 5. What was tried

Last read up to: **.NET 11.0.100, C# 15, Roslyn 5.12, Windows 11 26300** (2027-01-01). Append, never delete.

| API or technique | Since | Tried on | Result |
|---|---|---|---|
| `FSCTL_READ_UNPRIVILEGED_USN_JOURNAL`: what changed on the volume since a position, without admin rights, 2 to 5 us | Windows 8, NTFS | the check that no document changed, every semantic tool | shipped: 15 ms and 80 KB to 0.02 ms per call on 2,000 files, and it covers solutions of any size. Names come back empty, so match by file id |
| `NtQueryInformationByName` for time, length, change time and id in one call without opening the file | Windows 10 1709 | the proof of one file | shipped before 0.95 |
| `UnsafeAccessorType`: call an internal member whose types are internal, checked by the runtime | .NET 10 | Roslyn's `CompileMethods` with a filter instead of `Compilation.Emit` | shipped: 2,900 ms and 1,300 MB to 40 ms for one type. A test fails when Roslyn moves the member |
| one `CompilationWithAnalyzers` and one options clone per project instead of per document | any | the policy step of an edit | shipped: 4.9 GB to 1.5 GB on a wide rename |
| `Compilation.WithReferences` and `ReplaceSyntaxTree` in dependency order, so an edit across projects is judged by the files it reaches | any | `rename_symbol`, `edit_text edits=` | shipped: 15 s and 10.9 GB to 8.3 s and 2.8 GB on 36,000 documents |
| `XmlReader` into compact entries instead of `XDocument` | any | the `resx_*` tools | shipped: 1,249 ms and 828 MB to 0.3 ms warm |
| git answers kept while refs, index, config and working tree are proven the same | git 2.x | the git tools | shipped: 20 to 500 ms to under 1 ms |
| `TieredPGO=false` and `System.Runtime.TieredCompilation.CallCountingDelayMs=0` in `runtimeconfig.json` | .NET 8 | the precompiled package, where Roslyn's hot code stayed in the instrumented tier | shipped: 1,300 calls 43.7 to 22.9 s, every tool faster also in the last fifth of its calls, start-up unchanged. Measure the package as it ships (`PublishReadyToRun=true`), not a plain publish |
| `ProcessStartInfo.InheritedHandles`, `KillOnParentExit` | .NET 11 | child processes | refuted for this server: `I905` |
| `Process.ReadAllTextAsync`, `RunAndCaptureTextAsync` | .NET 11 | `ChildProcess` | refuted: nothing is kept on a timeout |

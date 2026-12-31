---
name: mine-sessions
description: Measure every Claude Code session for wasted tokens, time and calls and for code-quality slips, research better methods and new .NET, Roslyn and OS APIs in parallel, ship the ones a measurement proves faster or lighter, then log each measured finding as an open row in IMPROVEMENTS.md, commit and push.
argument-hint: "[weeks to scan, default 1]"
---

# Mine the sessions: measure, research, invent, log

`$ARGUMENTS` is the number of **weeks** to scan; absent or unparseable means **1**. Ask nothing, confirm
nothing.

The deliverable is rows in `IMPROVEMENTS.md` that make the next session cheaper, faster and better. Four
goals decide everything: **fewer tokens, less waiting, less memory, better code.** A row serves one of them with a
number. The allocation budgets are the second deliverable: every run makes them match what sessions really use.
The third is **faster tools now**: every run researches new APIs (M4c), tries at least three on the tools that cost the
most, and ships what the measurement proves.

**Read a reference when its phase starts, not before.** They hold the tables, thresholds and settled facts.

| Phase | Read first |
|---|---|
| M2 measure | `references/measure.md` (the first table; the rest only when a counter looks wrong) |
| M3 trim | `references/trim.md` |
| M4 speed | `references/speed.md` |
| M4b performance | `references/performance.md` |
| M4c new APIs | `references/apis.md` |
| M5 evidence and quality | `references/evidence.md` |
| M6 fusion and invention | `references/fusion.md` |
| M7 research | `references/research.md` |

## Hard gates

1. **No number, no finding.** Every row carries a count, a size or a time, and the window it came from.
2. **Nothing is too small to count, and a trim is real only once a tokenizer says so.** Small findings are
   summed into one row per family. A trim that measures zero (blank lines, trailing spaces, abbreviations) is
   not proposed.
3. **Nothing from another project's transcript leaves this machine.** `IMPROVEMENTS.md` is public. A row may
   name tools, parameters, counts, sizes, timings, error codes and a project's directory slug. Never source
   code, a path or type name inside another repository, ticket text, a prompt or a quoted result.
4. **Say tokens and characters both**, and prefer removing whole tokens over shortening words.
5. **Every claim names its instrument**, in this order: the corpus; a tokenizer before and after; a primary
   source, quoted; the workspace (`analyze`, `search_regex`, `get_symbol_source`, a `dryRun`). The corpus beats
   an outside claim. A claim with none of the four is `UNVERIFIED` and stays out of the backlog.
6. **What the agent wrote is corpus too**: its edits, its arguments, its narration, and the turns the user
   spent steering it. A section that prints zeros is a script defect until a control says otherwise.
7. **A pattern counted in text is a candidate, never a proof.** Confirm it on real source first, and drop a
   class this repository deliberately leaves off.
8. **A deleted call beats a shorter answer, and so does text the agent no longer has to type.** A `[speed]` row
   states hours or milliseconds and its lever: (a) delete the call, (b) parallelise it, (c) shorten it,
   (d) never make it, (e) teach the harness. (a), (b), (d) and (e) outrank (c) of equal size.
9. **Parallelism is a score**: under 10% redundant calls, 90% of independent work in parallel. Report which
   deficit dominates: unspent parallelism, unused batch parameters or redundant calls.
10. **A call that succeeded can still be wrong.** Lines nobody asked to change, a correct name refused, a
    built-in used because a tool gave up, an edit nobody verified.
11. **Price an answer by its lifetime.** A result is paid once and then re-read every turn until compaction, so
    rank payload by `carried`, and standing input by what it costs over the whole session.
12. **"The agent should have known" is not a diagnosis.** The schema, the default, the description or the
    `remedy:` is the defect.
13. **Usage decides what gets faster.** Tools are ranked by total time and total allocation over real sessions, never
    by what looks slow in the source. A performance row has a reproduction, a profile and a target of 5x.
14. **A new API is tried, not admired.** It exists in the referenced metadata, it is measured on a real solution before
    and after, both builds give the same answers, and what it cannot prove keeps the old way. Then it ships in this run
    or is written down as refuted with its version.

**Files this run may change:** `IMPROVEMENTS.md`, `IMPROVEMENTS-ARCHIVE.md`, the two research tables in
`references/research.md`, the table of `references/apis.md`, and `benchmarks/budgets.json` (a new step or a lower budget, never a higher one). Two exceptions
change the product in the same run, and the whole definition of done in `CLAUDE.md` applies to both: a `[metric]` finding
computable from one file's syntax (M7.4 of that file), and an API that M4c proved.
Scratch scripts live in the scratch directory, never in the repository.

**Not allowed:** `AskUserQuestion`, `ExitPlanMode`, `git add -A`, a `Co-Authored-By:` trailer, polling or
sleeping for background work. **No review** of any kind, by standing user instruction: do not spawn one and do
not report it as skipped. The two exceptions above are the only changes that get one.

**Subagents read the public web only (M7).** A brief never holds a path, a slug, a number or a quote from a
transcript. Everything that touches a transcript runs in this session.

## Tags

Every row opens with one tag after its id.

| Tag | A finding looks like |
|---|---|
| `[accuracy]` | a trap that cost a user prompt, a rejected edit, a confident wrong answer acted on |
| `[correctness]` | a call that succeeded and did more, less or something else than asked |
| `[speed]` | waiting, round trips, typed text, serial work with no dependency, a re-run that could not differ |
| `[quality]` | rework, copied code, weakened tests, skipped verification, an overridden gate |
| `[modern]` | legacy syntax or a dated API in code the agent wrote |
| `[perf]` | memory a tool call allocates, or slow code the agent wrote on a per-file, per-line or per-symbol path |
| `[cost]` | tokens that bought nothing, in any of the four streams of `trim.md` |

`[accuracy]`, `[correctness]` and `[speed]` rank first, tie broken by measured hours. Then `[quality]`, `[perf]`
and `[modern]` where a write-time lever exists. Then `[cost]`.

## M0 - Launch everything that does not wait

1. Invoke the `terse-sharp` skill; `load_workspace TerseSharp.slnx` if it is not loaded.
2. `Bash: git pull --ff-only` on `main`. `changed_files` records dirt that is not yours.
3. Create one task per phase, M1 to M11, M4b and M4c included.
4. Compare `BATCH` in `scripts/scan.py` with the live schemas. A tool that gained a list parameter and is
   missing from the map is a row, and this run scans with a scratch copy of the whole `scripts/` folder.
5. **One message** then carries all of these at once:
   - the scan, with the Bash tool's `run_in_background`:
     `D=.claude/skills/mine-sessions/scripts; python -B $D/test_scan.py; python -B $D/perf.py <weeks>; python -B $D/scan.py <weeks>`
   - the research subagents of M7.3, and the API scout of M4c beside them;
   - `read_text IMPROVEMENTS.md`, and `search_regex query="[Rr]eopen (with|when|if|once)[^|]{0,200}"
     paths=["IMPROVEMENTS-ARCHIVE.md"] matchesOnly=true` for M8. Each hit carries its line number, and
     `read_text ranges=["<line>"]` answers the whole row.

Background work wakes you. If nothing else is left to do, end the turn.

## M1 - No activity is a result

The scan prints `no transcripts in the window` and the newest one outside it. Report that and stop: no edit, no
commit.

## M2 - Read the whole scan

One pass, five sections: **A** payload, **B** speed, **C** emitted code and interventions, **D** economy,
**E** fusion and quality, then the summary lines and `TREND`. Read all of it. Never recompute a number by hand:
the scan is the measurement of record.

Check the three controls before trusting anything: `test_scan.py` printed `0 failed`, section C's
`POSITIVE CONTROL` is True, section D's explains 40 to 130% of the cache reads. A failed control is a finding
about the scan, and its section is not used.

## M3 - Trim every input and every output

Work `trim.md`: price the four streams, answer its four questions for the ten dearest lines of section D, then
run the tokenizer pass over terse's own responses.

A finding about the **user's own setup** (a schema never called, a long rules file, a chatty hook, a server
nobody uses) goes to the report's *Your setup* list with the exact setting to change and what it costs a week. It is
not a product row, and this run does not change settings.

## M4 - Speed

Work `speed.md`: where the wall clock went (tool time, model gap, typing), which calls of a task were not
needed, and what would have finished it sooner without changing a tool.

## M4b - Performance: tools, budgets and policies

Work `performance.md` over the output of `perf.py`: the five tools that cost the most time and the five that allocate
the most, each with a reproduction and its dear frames; the policy that would have stopped each cause; and the budgets,
brought in line with what sessions call. Every run ends with a changed budget file or the reason it already fits.

## M4c - New APIs: find, prove, ship

Work `apis.md`: from the dear frames of M4b and from what .NET, C#, Roslyn, git and the operating systems added since the
versions in its table. Try at least three candidates on the tools that cost the most, ship what is proven, and append every
result to the table. This phase is never skipped and never only a list of links.

## M5 - Evidence, interventions and quality

Open the transcripts behind the **eight** largest cost centres and state the cause of each. They live outside
every workspace, so built-ins are legal there: `~/.claude/projects/<slug>/<session>.jsonl`, subagents in
`<slug>/<session>/subagents/agent-*.jsonl`, and the same under `$CLAUDE_CONFIG_DIR/projects`. Confirm emitted-code
classes, rank interventions by the call before them, confirm `[correctness]` candidates on the fixture, and run
the quality pass (M5.5).

## M6 - Fuse, then invent

Read section E with the verdict table of `fusion.md`, apply the composite and batch floors, then run the
**invention pass**: three different mechanisms for each of the five largest cost centres, replayed on real
occurrences, survivors written as proposal cards. Every run reports at least the five attempts, also when none
survives.

## M7 - Research

Work `research.md`: the parallel fan-out, the peer sweep, the four depth steps, and the **second wave** of at
most three searches aimed at this week's worst numbers. New settled facts and peers are appended to its tables.

## M8 - Deduplicate, and reopen

Before writing or inventing anything, look every candidate up in the closed rows: `search_text queries=[<tool or
mechanism>, ...] glob="IMPROVEMENTS-ARCHIVE.md"`, up to ten candidates a call, then `read_text ranges=` on the rows
that look alike. The archive is over 1 000 rows: never read it whole.

- Already **open**: strengthen that row with the new number.
- **Shipped**, and the waste persists: either the fix misses this case (a new row naming the id) or nobody calls
  the tool (a discoverability row). Check the version first: a session older than the fix proves nothing.
- **Refuted**: not proposed again. A refuted approach in a `Rejected` cell stays refuted for that row.
- **Reopen conditions.** The archive holds rows closed *until a measurement says otherwise*. Read the list M0
  fetched, and for each condition this scan can test, test it. Met: a new open row naming the old id and the
  number. Not met: say so in the report.
- A row that names a counter this command was asked to measure is a task for this run.

## M9 - Write the rows

Next id is the highest `I<n>` across both files plus one. Append to `## Open` in one `edit_text` call, five
cells, one line each:

`| **I<n>** [tag] <what was measured, in how many sessions, over which window> | <tool or document> | <one concrete change> | <saving: hours, ms or MB for [speed]; calls and tokens otherwise; plus the lever letter> | <approaches refuted in this run, or —> |`

- A `[modern]`, `[perf]`, `[quality]` or `[correctness]` row names the call that confirmed it.
- **Every row names the counter the next scan reads to see whether the change worked.**
- Fixing a fallback outranks a new capability; a better default or parameter outranks a new tool; teaching the
  call site outranks both when the capability already exists.
- A finding stands alone from 200 tokens or one call a session, 500 ms a call, or a named accuracy or quality
  gain. Below that, aggregate by family. Anything dropped is named in the report with its cost.

## M10 - Verify, commit, push

1. `read_text paths=["IMPROVEMENTS.md", "IMPROVEMENTS-ARCHIVE.md"] headings=true`: two headings each. Every new
   row has five cells and a fresh id.
2. Read every new row once more against gate 3. This is the last moment before it is public.
3. `changed_files` shows only the files this run may change.
4. `git add` those paths by name, `git commit -m "Log I<n>-I<m> from the <N>-week session scan"` with the
   summary lines as the body, `git push origin main`.

## M11 - Report

Short, and in this order. A table only where it compares.

1. **Speed**: calls and minutes per task, gap p50, parallelism score, each against `TREND`; the dominant deficit.
2. **Tokens**: the four streams with their price, cache hit rate, re-primed volume.
3. **Performance**: the dearest tools in time and memory, `SLOWER` and `BETTER` against the version before, budgets added
   or lowered, and the policy rows. **New APIs**: what was read, each candidate tried with its before and after, what shipped.
   **Quality and correctness**: each non-zero signal, and what two opened sessions showed.
4. **New rows**, highest value first, one line each; then strengthened and reopened rows.
5. **Inventions**: the survivors as cards, the killed ones with the reason.
6. **Research**: what was adopted, what contradicted it, what is `UNVERIFIED`; new peers.
7. **Your setup**: settings worth changing, with the price of leaving them.
8. **Goal ledger**: one line per tag, naming its rows or why it came back clean. A missing line is a degraded run.
9. **Dropped**, controls, this run's own calls and calls per message, and the commit.

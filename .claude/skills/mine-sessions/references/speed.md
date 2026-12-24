# M4 — The speed pass: read section B against the five levers

Tokens are half the prime directive; **speed is the other half, and it is the half the user actually
waits through.** A server that answers cheaply but turns the loop 26 times to finish one task has lost
the session.

## M4.1 — The baseline every threshold is calibrated on

The 1-week window of **2026-08-26** — 305 transcripts, 36 075 calls, 663 task cycles:

| Measured | Figure | Lever |
|---|---|---|
| **fan-out** | **1.165 calls per assistant message; 14.3% of messages carry two or more** (52 292 messages, 60 912 calls, histogram 1:44 810 2:6 768 3:470 4:170 5+:74), so **8 620 round trips were already deleted = 14.7 h of gap not paid** | **(b)** — free, and the largest remaining `[speed]` headroom. Measured A/B in-loop: 8 outlines one-per-message = **151.4 s** wall (2.9 s tool, **148.5 s gap**) against **10.2 s** as one `paths=[…]` call — **14.8×, 98% of it gap** |
| **model gap** | **102.9 h**, p50 **6 097 ms**, p90 21 648 ms, over 35 967 gaps | the floor under every round trip. It is why **(a)/(b)/(d)/(e) beat (c)** |
| **verification** | **64.5 h** over **4 856** calls = **41% of all tool wall time**, **7.3 verification calls per task cycle** | **(d)** — `run_tests` alone is **58.0 h**, 2 454 calls, mean **85 s**, p99 **965 s** |
| **duplicates** | **3 008** identical calls in-session = **15.7 h**; `run_tests` **1 183** of 2 454 (48%), `build` **787** of 1 053 (75%) | **(a)** — 1 154 identical verification calls re-issued **under 5 minutes** apart |
| **shell text tools** | 2 369 `Bash` calls = **18.1 h** = 51.5% of all `Bash` wall time | **(d)** — the fallback class the guard exists to delete |
| **bare `sleep`** | **156** calls, **25 307 s = 7.0 h**, largest single **580 s** — later measured down to 15 calls / 175 s while `TaskOutput` polling took its place at **14.08 h, 193 calls, p90 at the 600 s ceiling** | **(d)** — the waiting moved, it did not stop. Any new wait primitive is the same row |
| **subagent** | 184 `Agent` calls, **6.4 h**, p99 **2 303 s**, max **6 589 s** (110 min for one) | **(c)/(d)** — scope the delegation or do not delegate |
| **the tail** | after the last edit: **15%** of post-first-edit wall, mean 6.8 calls, p90 **11.1 min** | the end-of-task gate is real but is **not** where the hours are — the interleaved `edit → run_tests → edit` loop is |

**Second baseline, the week to 2026-12-04** (460 transcripts, 41 307 calls, 1 325 cycles): 30.6 calls and
10.0 min per cycle, gap p50 7 649 ms and 124 h in total, 1.341 calls per message with 27.5% multi-call,
verification 65.0 h, 872 guard denials. The gap is 49% of active time. It is counted once per message here, so
its hours do not compare with the table above.

**Typing is the gap.** The wait before a call grows with what the agent has to type for it: p50 4.6 s under
200 characters, 15.4 s under 4 000, 40 s under 16 000, 132 s above. 1 581 messages over 4 000 characters cost
26.4 h in that week. So a row that removes typed text is a `[speed]` row first: price it as `typed
characters removed x the slope between two buckets`, and rank it beside a deleted call.

Judge every `mcp__terse-sharp__*` tool against that distribution, not against a feeling:

- a `p90` above the corpus `p90` on a *read* tool is a defect: a read is supposed to be the cheap end.
- a `p99` more than 5× its `p50` is a **cold path** — first call after a load, an eviction, an
  analyzer assembly load, a lazily built compilation. Name the trigger.
- a `tot` in the tens of minutes on a read tool is a **budget** problem regardless of `p50`.
- compare against the built-in it replaces where the corpus has both. **A terse tool slower than the
  `Grep` it replaces is a product defect even when it returns fewer tokens.**
- **a tool whose `dup` count is a double-digit share of its calls is a caching row, and on a
  `VERIFY` tool it is the single most valuable row this phase can produce** — the answer could not
  have changed, and the server is the only thing that can prove it.

## M4.2 — The parallelism deficit, ranked before anything else

Gate 9's three counters convert in this order, because that is their cost order:

1. **unused batch parameter** — the capability exists and was not used. Lever `(e)`: a `SKILL.md`
   swap row, a `[Description]` opening line, a `remedy:` on the second consecutive call, or a guard
   that answers the run with the batch form. **Zero server work, applies to every future session.**
   Price it as `calls in runs × (gap p50 + tool p50)`.
2. **unspent parallelism** — two provably independent calls issued in two messages. Lever `(b)`.
   The published evidence says prompting alone is not sufficient — an LLM-Tool-Compiler result found
   that even detailed instructions to batch do not guarantee multi-tool emission, and the W&D study
   (ICLR 2026) got reliable width only by **injecting the request immediately before the call**, not
   by stating it once in the system prompt. So a row here whose only mechanism is "add a line to
   `CLAUDE.md`" is weak; a row that puts the reminder **at the moment of the call** — a `PostToolUse`
   or `PostToolBatch` hook, a `remedy:` line, a deny message from `ToolGuard` — is the strong form.
   **The `PostToolBatch` nudge is live again since I931, behind a per-session hold-out: read its two arms
   before judging it.** The scan's `single-read next message multi-call` line is context, not a verdict: it mixes the nudged
   and the held sessions. Since I1064 the hold-out is 10% of sessions, not half, so the held arm of one week is
   small: pool weeks after that release, and reopen I931 only when the nudged arm is not above the held arm at n>=100 per arm.
3. **redundant share** — identical arguments, one session. Lever `(d)`: the server can *prove* the
   answer did not change (no write in between) and say so instead of recomputing.

**Then check whether speculation is even on the table.** Section B prints the gap share of active
time. PASTE (Microsoft Research, 2026) reports **48.5% lower task completion time and 1.8× tool
throughput** from executing predicted tool calls while the model is still thinking — but it reports
the breakeven too: where tool-idle time is under ~5%, speculation *loses*, and one published run went
from 128 s to 162 s. Only propose a prefetch/speculation row when the corpus gap share clears that
bar and the tool is side-effect-free; a state-changing tool needs the graded form (dry-run, staging),
which in this server means `dryRun=true`, and that is a much bigger row than it looks.

## M4.3 — The three questions this phase must answer in writing

1. **How many calls did one task take, and which of them were not needed?** Duplicates, error retries,
   verification re-runs, unspent-parallel pairs, unused-batch runs, and the second half of every
   same-target chain are all "not needed" — sum them and state the share of `calls per task cycle`
   they represent.
2. **Where did the wall clock go?** Tool time, model gap, and the unaccounted remainder, each as a
   share of turn wall time. A phase that reports tool time only has hidden the larger half.
3. **What would have made the agent finish sooner without changing a single tool?** Parallel
   `tool_use` blocks, a batch parameter it already has, a verification it did not have to re-run, a
   wait it did not have to serve. These are `SKILL.md` / `CLAUDE.md` / guard / hook rows, they cost no
   surface, and the corpus says they are the biggest ones available.

## M4.4 — Memory

The server is a long-lived stdio process holding MSBuild workspaces:

1. `workspace_status verbose=true` — it prints every live `terse`/`testhost` pid with resident megabytes (shipped as `I100`).
   Record RSS now, after a `load_workspace`, and after an `unload_workspace`.
2. Divide by `documents=` from `workspace_status` for a cost-per-document figure, and compare across
   the workspaces the corpus shows being loaded. The retainer is Roslyn's compilation tracker on the
   live `Solution`; a number quoted without forcing a gen2 collection first is not a leak measurement.
3. Look for the LRU behaving badly in the corpus: repeated `load_workspace` of the same solution
   inside one session (an eviction that cost a full reload), or `AmbiguousWorkspace` errors implying
   several roots resident at once.
4. On the source side, price the allocation gate in `CLAUDE.md` against reality: pick the two hottest
   per-file/per-line paths the corpus exercises most (usually `TextSearchService`, `FileService`,
   `ResponseBuilder`, `OutlineService`) and `analyze` them down to `info`. `CA1859`, `CA1822`,
   `CA1865` and friends are real per-call costs at solution scale. Do **not** fix anything here — this
   command edits two markdown files. Log it.

Anything measured in this phase is a row with an **hour, millisecond or megabyte** figure in its
`Expected saving` cell, plus the lever letter from gate 8 — never a token figure. Mixing the two units
in one cell is how a saving stops being comparable across runs.

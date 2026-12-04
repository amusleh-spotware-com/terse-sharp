# M6 — Composite, batch and new-tool synthesis

Section B's sequence axis and M5's round-trip evidence say where the agent spent **two calls on one
answer**. This phase turns that into candidate changes, and it is the only place in this command where
the question *"should there be a new tool?"* may be asked. Asked anywhere else it produces a
tool nobody calls, paid for in every request of every session.

**Six mechanisms, ranked. Take the first one that covers the measured chain:**

| # | Mechanism | Why it ranks there |
|---|---|---|
| **1** | **Make the first response carry what the second was called for** — the id the caller re-derived, the count it re-queried, the declaration it looked up | a format change: no surface, no parameter, no schema token, and it deletes the whole second call |
| **2** | **Teach the call site** — a `remedy:`, a `[Description]` opening line, a `SKILL.md` swap row, a `ToolGuard` deny that names the batch form, a hook that fires at the moment of the call | lever `(e)`: zero server work, and it is the only mechanism that reaches sessions of other agents. The W&D result says the reminder must land **at the call**, not once in a system prompt |
| **3** | **Add a parameter that fuses the pair** — `usages=true`, `source=true`, `context=N` | one schema line against one deleted round trip. Default stays **off**, or every caller pays the fused payload for the case it did not want |
| **4** | **Make the existing tool take a list where it takes one** — the batch case, derived from the runs and unused-batch histograms, never from a feeling | one parameter, N−1 round trips deleted |
| **5** | **Aggregate server-side, or answer by reference** — return the computed answer instead of the rows it was computed from; return a handle (path, symbol id, stored query) the agent can re-enter instead of the payload | the measured industry lever: NVIDIA's harness reached 82.2% on SWE-bench Verified at **29 LLM calls / ~1.1 M tokens per task** against 66 calls / 2.2 M for the comparison, largely by making tool results **live variables with a bounded preview** rather than context text. Anthropic's just-in-time guidance is the same shape: keep lightweight identifiers, load on demand |
| **6** | **A new tool** | only when 1–5 cannot express it, and only against the surface cost priced in M3.4 |

## M6.1 — The composite floor

A chain `A -> B` is a candidate only when **all four** hold, each with its number from section B:

- **frequency** — ≥1 occurrence per session on average, or ≥20 in the window;
- **adjacency** — B is A's *immediate* successor, so a fused call would genuinely have removed a turn;
- **same target** — `same-target` is ≥50% of the pair's count. A pair that mostly walks on to a
  *different* file or symbol is a workflow, not a composite;
- **the intermediate is discarded** — read two occurrences in the transcript and confirm A's payload
  was used only to derive B's arguments. Where A's payload was itself an answer, fusing saves the
  round trip but **not** the tokens; the row says which of the two it claims.

The `intermediate=` column is A's **mean payload over all its calls**, not over this pair's calls — an
estimate, and it is labelled one.

**The counter-case that caps this phase, and it is already refuted: a composite whose second half
fires in fewer than half the cases makes the common case more expensive.** Break-even is
`P(second call) × cost(second call) > cost added to every first call`. Compute it. A candidate that
does not clear it goes in the row's `Rejected` cell, not into the backlog.

## M6.2 — The batch floor

A run of ≥3 consecutive calls of one tool is a batch candidate only when:

- it appears in **≥3 different sessions** — one session's loop is a task shape, not a tool defect;
- the deleted per-call cost is measured: argument framing (`in=… ch/call`) plus per-response framing,
  times the calls inside runs, **plus** `count × gap p50`, which is usually the larger half;
- **the fan-out histogram is read first, and it cuts both ways.** Where the agent already issues
  several `tool_use` blocks in one message, those calls are parallel and a batch parameter only wins
  if the *responses* share framing that could be emitted once. Where the run is serial, the finding is
  the bigger one: the agent serialised calls it never had to.
- **if the tool is already in `BATCH`, this is not a batch row at all** — it is an `unused batch
  parameter` row, mechanism 2, and it outranks every new parameter in this phase because the code is
  already written.

Two constraints every batch proposal states, or it is not implementable here:

- **it answers per item.** A batch that fails whole because item 7 was not found is worse than N
  calls, because the agent cannot tell which item failed: per-item status, per-item error code.
- **it scopes per item.** A batch whose items span workspaces or projects resolves each one — a helper
  that re-derives scope from the raw path answers wrongly and silently, which is a shipped trap in
  this repo, not a hypothetical.

## M6.3 — The re-fetch, duplicate and steer signals

- **re-fetch** (one target, several tools, one session) names the fusion nobody asked for — the same
  file outlined, read and diffed. Rank by count; the row is almost always mechanism 1.
- **`dup`** is the same call twice with identical arguments. That is never a composite: it is an
  **idempotence or a caching** row, or evidence the first answer was not trusted. Say which.
- **`steer`** followed by the same tool with a wider cap is a **default** row, not a new tool — the cap
  is wrong for that tool's real payload. Quantify the overflow, not the call.

## M6.3b — Read section E: fuse, parallelise, or leave alone

| `p` (last call follows) | `linked` (it used the result) | Verdict |
|---|---|---|
| over 50% | over 50% | **fuse**: the first call can feed the second. A default, or a parameter on the first tool |
| under 50% | over 50% | an **opt-in parameter**, off by default |
| over 50% | under 20%, not marked `[ordered]` | **parallelise** or batch: nothing flows between them, so one message carries both |
| over 50% | any, marked `[ordered]` | never parallelise: the second depends on what the first left on disk. One call that does both, in order, is the only fusion |
| any | any, marked `[same message]` | an edit and the run that checks it: **send both in ONE message**, edit first, because the client runs them in order. Section E counts both forms. The other lever is a **gate on the write**: the edit answers with the verdict |
| under 50% | under 20% | leave it alone |

The half rule is AWO's: extend a chain only while the next call takes more than half of what leaves the
last one. AWO also reports fused tools going unused (16 to 31% uptake) when tasks diverge early, so a
parameter on a tool the agent already calls beats a new name it has to discover.

## M6.3c — The invention pass

The floors above only find what the agent already does badly in a row. This pass looks for what it should
never have to do. For each of the **five** largest cost centres of the whole scan (hours or BIE), write at
least **three different mechanisms**, and make them differ in kind:

- one that **deletes** the call, the text or the wait outright;
- one **taken from a peer tool or a paper** (`research.md`), named;
- one nobody ships yet. A wrong idea costs a line here, so be bold.

Then kill them. Replay each survivor on **five real occurrences** from the transcripts: what would the new
answer have contained, would the next call still have happened, what would it have cost? An idea that fails
three of five goes to the Dropped list with the reason.

**Proposal card**, one per survivor, which becomes the row:

| Field | Content |
|---|---|
| Name and shape | the tool and parameters, as a call the agent would type |
| Replaces | the exact sequence, with count, sessions, `p` and `linked` |
| Saves | calls, seconds and tokens a week, computed from the scan |
| Costs | schema tokens on every turn, plus the payload added to calls that did not need it |
| Can be wrong when | the case where the fused answer misleads, and what it says then |
| Found by | how an agent that never heard of it ends up calling it |
| Proven by | the counter the next scan reads to see whether it worked |

**Seeds, each a hypothesis with the counter that decides it.** Check the archive first; a refuted approach
stays refuted unless its own reopen condition is met.

| Seed | Decided by |
|---|---|
| an edit that answers with the scoped test verdict (`I422`, deferred until edits are followed by a scoped test run more often than by `analyze`) | `edit_text -> run_tests` 745x in the week to 2026-12-04, 97% of `run_tests` scoped |
| the guard answers a denied read-only command instead of refusing it, so `git status` costs one call and not two | `guard denials`, 871 a week, the suggested call taken 38% of the time |
| anchors that are addresses: a line range plus a short check in place of quoted `oldText` | `edit_text.oldText` echo, 61% of 1.7 M characters |
| a re-read answers only what changed since this session last saw the file | `again` per tool |
| a patch form for `write_text` over an existing file | `write_text.content` echo, 31% of 4.2 M characters |
| a hook that de-frames `Bash` output before the model sees it | `carried` of `Bash` |
| stage, verify the staged set and commit in one call | `Bash(git add) -> changed_files -> Bash(git commit)` |

## M6.4 — Conversion

Every candidate leaves this phase as a row whose `Tool` cell names **the existing tool and the
parameter**, unless mechanism 6 won on the arithmetic — in which case the row states the surface cost
it beat and the chain it deletes. `Expected saving` is `calls per session × tokens per call`, or
`calls × (gap p50 + tool p50)` for a `[speed]` row, both from the scan, never an estimate of how nice
the tool would be. Anything that cleared no floor is named in the report's Dropped list with its
measured count, never silently.

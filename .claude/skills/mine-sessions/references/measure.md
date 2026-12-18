# Reading the scan, and why it counts the way it does

## Sections D and E

| Block | What it proves | What to do with a big number |
|---|---|---|
| POSITIVE CONTROL | the share of billed cache reads the ledger explains (60% on 2026-12-04) | under 40% or over 130% a counter is broken: log nothing from D |
| FIXED PREFIX | text re-read on every turn: rules files, skill and agent listings, MCP instructions | `trim.md`, input side |
| SCHEMA LOADED, NEVER CALLED | a tool definition carried through a session that never used it | built-ins and other servers: the user's settings. Terse tools: profile, description, deferral |
| RESULT LIFETIME | `once` is what the answer cost, `carried` what re-reading it cost until compaction | rank payload rows by `carried`, never by `once` |
| `again` | text already delivered since the last compaction | a delta answer or an `UNCHANGED` marker |
| `unused` | lines sharing no distinctive word with anything written later. An UPPER BOUND, because reasoning is sealed: a line can be read, used and never quoted | compare tools with it; never state it as waste |
| `tail` | unused text after the last used line | a high `tail` on a capped listing: the cap is too wide |
| TYPED BY THE AGENT | characters per parameter; `echo` is text already shown or already typed | an anchor, a token or a reference in place of the text |
| model gap by size | seconds of waiting per size of the call typed | typing is wall clock: 4.6 s under 200 characters, 132 s over 16 000 |
| STEERING TEXT | how often a `next:`, `remedy:` or `outline:` line was followed within two calls; one `lift <tool> paths=[...]` or `symbolIds=[...]` row per tool emitting an I217 lift line, followed when two or more of its entries reach the next two calls | under about 10%: reword it, move it, or delete it |
| SEQUENCES | `p` is the chance the last call follows; `linked` says it used the result before it | `fusion.md` |
| QUALITY SIGNALS | rework, duplication, weakened tests, skipped verification, overridden gates | `evidence.md`, M5.5 |

`bash breakdown` places a shell text call by its literal leading `cd` target, else by the session working directory:
`.NET tree` when a `.sln`, `.slnx`, `.slnf` or `.csproj` sits at or above it, `other tree`, or `dir gone` for a folder
that no longer exists. Only `.NET tree` is a guard question; the rest is project mix.

`TREND` compares the run with the newest earlier window end over the same number of weeks; a second scan ending on
the same day replaces that day's line instead of appending one. Only numbers are kept, in
`mine-sessions-history.jsonl` beside the `projects/` directory, outside the repository.

**Measured placebo, do not add it back:** arguments passed at their empty or false default. About 1 000 a
week at ~6 tokens, and half carry meaning (`newText=""` deletes, `baseRef=""` widens).

## Extending the scan

A question no section answers is answered by extending a **copy of the whole `scripts/` folder** in the scratch directory, then logging a
row that names the counter. After a change to the shipped files `python -B test_scan.py` must print
`0 failed`, and a new counter gets a line in that test's `expected` table.

## Corrections 12 to 21 (2026-12-04)

12. **Usage is billed once per message.** One assistant message is written as several records and each
    repeats its `usage`. Summed per record, one week read 102.8 M output tokens against a true 35.3 M, and
    32.5 G cache reads against 14.1 G. Token figures step down here: that is not a saving.
13. **Every refusal has a class.** 1 430 of 2 570 errors were `unlabelled`; 871 of them are guard denials.
14. **Subagent time comes from subagent transcripts.** `Agent` is asynchronous, so its tool result measures
    the launch (p50 217 ms). Idle gaps over ten minutes are left out.
15. **Attachments are logged, not all sent.** The old ledger called 227 MB "injected context"; most of it is
    a snapshot kept for the log. What was really sent is the FIXED PREFIX.
16. **A shell step is named by its verb** (`Bash(git commit)`), so a sequence can name a composite.
17. **The report prints no padding**, for the reason `trim.md` gives.

18. **A compaction summary is not the user speaking.** 63 of 111 "interventions" in one week were the text
    `This session is being continued...`; `gate reminder` and `redo` were nothing else. Intervention counts step
    down here, and an edit cycle no longer ends on harness text.
19. **One message waits once.** The model gap was summed per call, so parallel siblings each paid the same wait:
    158 h a week against a true 124 h. Gap hours step down here.
20. **A label is never a value.** Parameter names come from the tool's own schema and denied commands from a fixed
    list, so a path used as a key or a denied target cannot be printed.
21. **Order can live on disk.** A pair where either call writes, or the second verifies, is marked `[ordered]`
    and is never advice to parallelise.

## Why the first eleven counters are defined the way they are

**The schema below was verified against 282 061 records on 2026-08-08**; every field named here was
counted, not assumed.

**Corrections 1 to 11 this script encodes, each one a measured mis-report in a version before it:**

1. **It reads every record class, not just the ones with a `message.content` list.** That guard alone
   dropped **73 915 of 282 061 records (26.2%)** — every `turn_duration` (348.0 h of wall clock),
   every `compact_boundary`, every `api_error`, every permission denial, and 70.0 MB of `attachment`
   context.
2. **It has a time axis.** Pairing `tool_use.id` to `tool_result.tool_use_id` and subtracting the two
   records' `timestamp` values resolves **99.6%** of calls (73 186 of 73 448) and yields
   p50 367 ms / p90 12 437 ms / p99 182 810 ms over 190.6 h. Without it the whole `[speed]` goal is
   unmeasurable.
3. **It keys tokens by `message.model` and splits `cache_creation` five ways.** The corpus spans
   **8 models**, and cache writes are **97.1% one-hour** (797 152 487 vs 24 013 041), which bills at
   2.0× base input against 1.25× for the five-minute tier — while cache *reads* are **98.8%** of all
   input-side volume (33.30 B vs 387.9 M). Summing four counters unweighted is not a cost model. It
   reports a **base-input-equivalent** total rather than dollars, because a price it cannot prove is
   exactly the confident wrong answer this repo bans. It also reports the **hit rate** and the
   **mid-session re-prime** volume, because a cache write after the sixth message of a session **whose
   `cache_read` fell against the previous message** means the stable prefix was broken — tool-schema churn, a reordered block, a rewritten history — and the
   invalidation is asymmetric: the broken prefix loses the 10% read rate *and* re-pays the 25% write
   premium over the whole prefix.
4. **It counts the payload that leaves the transcript.** `toolUseResult.persistedOutputSize` (52
   records, 13.1 MB), the `tool-results/` sidecar directory (257 files, 71.7 MB), 70.0 MB of
   attachments — `skill_listing` alone is **39.0 MB** — and 4 685 `mcpMeta.structuredContent`
   payloads. `len(tool_result.content)` sees none of it.
   **Do not price `thinking` from its text.** Recent transcripts persist a *sealed* block: `thinking`
   is the empty string and only `signature` survives (475 of 475 in a spot-checked window), so a
   character count silently reports zero. Thinking bills as output and is already inside
   `output_tokens` — count the blocks, report how many are sealed, take the cost from the ledger.
5. **It divides errors by calls and attributes cost to a skill, a server and an agent.** A raw error
   count ranks the busiest tool first; a *rate* found the real defects — `Write` **12.4%**
   (397/3 198) against `read_text` **0.0%** (0/2 766), and inside TerseSharp itself `find_usages`
   **7.7%** (17/222) and `find_files` **7.6%** (16/211), two tools whose arguments an agent evidently
   guesses wrong.
6. **It scores parallelism three ways, and that is the whole input to gate 9.** A histogram cannot see
   a composite, a batch or an unspent parallel pair: all three are properties of *call order inside
   one session*.
   - **chains** — A immediately followed by B, with the same-target share and the intermediate payload
     a fused call would never return;
   - **runs** — ≥3 consecutive calls of one tool, the batch signature;
   - **fan-out** — `tool_use` blocks per API `message.id`, the parallelism the agent already achieved
     unaided, which any batch parameter has to beat rather than duplicate;
   - **unspent parallelism** — two adjacent messages each carrying exactly one call, where **none of
     the second call's string arguments appears anywhere in the first call's result**. That is a
     computable proof of independence, so the pair could have been one message and its whole model gap
     was paid for nothing. A shared literal — a workspace name, a common path — counts as a dependency,
     but textual independence cannot see that a verification reads what a write left on disk, so a
     pair whose first call writes (a mutating tool or `Bash`), whose second verifies, or that is a
     verdict followed by a write is dropped before the textual test. Its gap is measured from the first
     call's **result**, never from its message start, so tool time is not counted as gap. It groups calls by
     API `message.id` **before** pairing them: the JSONL splits one message of N `tool_use` blocks into
     N records, so a detector that walks records would compare a message's own parallel siblings —
     which are independent by definition — and report the corpus's best behaviour as its worst;
   - **unused batch parameter** — consecutive calls of a tool that *already* accepts a list
     (every tool `BATCH` names - 27 today, `read_text paths=` to `run_tests projects=`/`tests=`)
     where no call in the run passed it and every call shares the scope `SAME_SCOPE` names - two
     `search_text` calls over different globs are two file sets,
     not a missed `queries=`. This is the highest-value class the script produces: the capability
     shipped, the agent did not use it, so the lever is `(e)` teaching and costs no server change at
     all;
   - **redundant share** — identical arguments inside one session, against MCP-Bench's `<10%` bar. A
     verification call counts only when no write or `Bash` ran between the two: an identical `build`
     after an edit is the correct re-run, the instrument `CLAUDE.md`'s definition of done uses.

7. **It reads `tool_result.content` as text, not as JSON.** The content arrives as a **list of
   blocks**, and the old line `text = content if isinstance(content, str) else json.dumps(content)`
   turned every one of those into a string starting with `[` — so `text.lstrip().startswith('ERROR ')`
   was False for **every** TerseSharp refusal, which returns its error as ordinary text with
   `is_error` unset. Measured on one 1-week window, flattening the blocks turned up **96
   `CompileRegression`, 25 `SymbolNotFound`, 18 `AmbiguousSymbol`, 14 `DocumentNotFound`** that the
   previous script scored as *successful calls*. The same line fed `result_chars`, `payloads` and the
   whole trim ledger, so section A was counting JSON escaping and block framing as payload: **the
   payload and trim numbers step down at this fix**, and a trend comparison across that boundary must
   say so rather than reporting an improvement nobody shipped.
8. **It scores what a successful call DID, not only whether it failed** — gate 10. Three ledgers, all
   inside the existing pass, all deliberately under-reporting:
   - **collateral** — a successful edit whose `changedLines=N` exceeds what its own payload can
     account for. The bound is per shape: an **insert** (`add_member`, `xaml_add_element`,
     `razor_add_element`) may change `asked + declarations + files` lines, one separator per file and one per `declarations=` entry (`I778`); a
     **replace** (`replace_symbol`, `replace_symbol_body`, `edit_text`, `xaml_set_property`,
     `resx_set`, `razor_set_attribute`, `project_set_property`) may change `asked * 2 + 2`, because a
     diff counts the removed lines too. Whole-file (`write_text`) and deliberately cross-file
     (`rename_symbol`, `change_signature`, `move_type_to_*`) tools are **excluded**, since their
     change is not bounded by their payload. `asked` comes from the same `harvest()` the emitted-code
     regexes already use, plus every `add=` helper (its lines and one separator) and every
     `usings=` line (one each, plus one separator), and every `oldText` an `edit_text` removes, top-level or in an `edits=` entry - a `replaceAll=true` call is skipped, since its occurrence count is not in the payload (`I778`) - because the call asked for those too - so this
     costs one comparison. A verify gate counts red on `FAILED`, `ERROR ` or `errors=[1-9]`, never
     on the substring `error`, which `errors=0` satisfies. The histogram is printed beside the counts
     because **the mode is `+1`** — the benign separator line — and a reader who does not see that
     will read the whole class as collateral.
   - **refusal and recovery** — the trap scan now runs for **every** tool, not only edit tools, the
     error code is attributed **per tool** (`code_by_tool`), and the call that followed a refusal is
     recorded with it. The share of those recovery calls that went to a **built-in** is the product
     defect: it is the measured moment an agent gave up on the server. One week: **942 recovery
     calls, 29% of them to a built-in, ~1.5 h of model gap re-paid.**
   - **reshaped retry** — consecutive calls whose target argument differs but whose **leaf** (last
     dotted segment, doc-id prefix and parameter list stripped) is the same: the
     `Ns.Type` → `Type` → `T:Ns.Type` walk. It compares symbol- and path-shaped keys only, never
     `command`, or every failed shell retry lands in it. This is the fingerprint of a resolver
     refusing a name the caller already had right, and `dupes` cannot see it because the arguments
     are not identical.

9. **It counts what a batched edit asked for, and pairs only messages inside one turn.** The
   2026-10-10 run (`I755`) found three over-reports: `harvest()` skipped `declarations=[...]` string
   arrays and a `retryWith` replay carries no payload at all, so collateral read **35 calls / 748
   lines** where the truth was **27 / 62**; the unspent-parallelism gap summed **760 h** against a
   71.7 h turn wall because a pair could straddle a user prompt; and the `read_text` unused-batch
   count included runs carrying a line range, which `paths=` cannot express (`I283`). The collateral
   bound now sums `changedLines=` over every file and allows one separator per file, a replay is
   skipped, each message records the user-turn index it fell in so only same-turn messages pair, and a
   `read_text` run counts toward `BATCH` only when no entry carries a range. A trend across this fix is
   not comparable on those three counters - say so rather than reporting an improvement.

10. **It counts every `tool_use` once, and skips the records that only replay one.** Claude Code now
    re-logs a request in `api-request` and `api-request-blob` records whose `message` carries
    `tool_use` and `tool_result` blocks already seen. The 1-week scan to 2026-11-13 read **9 453 of
    35 063 `tool_use` blocks (27%)** twice: calls read 34 997 against a true 25 620, the redundant
    share **19.1%** against **4.9%**, and no-write read duplicates 2 626 against 5 (`I908`). The
    script skips both record types before it reads `message`, drops any `tool_use` whose id it has
    already counted, prints both counts beside `records` and as `skipped=` on the `CORPUS` line, and
    asserts that no id was counted twice. The 2026-11-07 run (`c84aa03`) may already carry part of
    the inflation, so a trend across this fix is not comparable on calls, fan-out, the redundant
    share or the duplicate rows - say so rather than reporting an improvement.

11. **Four counters stopped misreporting (`I933`).** The 2026-11-20 run found the `sync file I/O`
    pattern matching `File.ReadAllTextAsync(`, the overload the async gate asks for, so it now refuses
    an `Async` suffix; `BATCH` named 4 of the 21 tools that take a list (384 unused-batch calls on the
    shipped map against 708 on a widened one in that run), so it names all 21 and a run counts only
    when its calls share the scope `SAME_SCOPE` names - two searches over different globs are two file
    sets, and `format` then `format verify=true` is two questions; M4.2's single-read share is printed
    per ISO week of the message timestamp; and `PowerShell` `Start-Sleep` is counted beside the `Bash`
    sleeps on its own line. The unused-batch trend is not comparable across this fix - say so rather
    than reporting a regression.

12. **Three more counters stopped misleading (`I972`).** An edit followed by its verification is marked
    `[same message]` and not `[ordered]`, and section E counts how often the pair took two messages and
    how often one. `BATCH` gains `delete_symbol`, `gate`, `resx_set`, `workspace_status` and
    `xaml_validate`; a bare `gate` or `workspace_status` names no item and is not a missed list.
    `rerun_failed` stays out on purpose: `tests=` filters one replay, it does not join two. Removed
    assertions are paid back by those added later in the session; only text a call surely adds counts,
    so a `replace_symbol` pays back nothing except its `add=` helpers.

**Two refinements, so the script does not over-claim either:**

- **`toolUseResult` is on 76% of tool results, not all of them** (55 602 of 73 426). Read it when it
  is there; never assume it.
- **Structured truncation and the substring steer measure different things** — `toolUseResult
  .truncated` fired **20** times, the `narrow with` / `(truncated=true` sniff **1 530**. The boolean
  is harness-level truncation, the sniff is TerseSharp's own steer. Keep both; neither subsumes the
  other.

**Privacy, mechanically enforced:** the boilerplate section prints a line only when it appears in ≥3
different projects and contains no path-shaped text, which is what makes it *tool framing* rather
than user content. Never widen that filter. `line_freq` is pruned at 300 000 entries, so past ~8
weeks that section is a floor, not a total — say so in the report. The unspent-parallelism detector
holds result text in memory **capped at 20 000 characters per call** and prints only tool-name pairs;
the intervention cues print labels and counts and never a matched string.

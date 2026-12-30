# M5 — Read the evidence behind the top offenders, and confirm what the regexes only ranked

The aggregate says *what* is expensive; only the transcript says *why*. For the **top eight** cost
centres from M2–M4 — a tool with a huge chars/call, a `Bash` class, a duplicated call, a `p99` spike,
an unspent-parallel pair, a subagent file — open the specific `.jsonl` and read enough of the
surrounding turns to state the cause. Use `python` one-liners or `Read` on the transcript (it is
outside every workspace, so built-ins are legal); never paste what you find.

| Class | Signature in the data |
|---|---|
| **Fallback** | a built-in used where an MCP tool existed — `Grep`/`Read` on `.cs`, `Bash: git status`/`git diff`, `dotnet build`/`test`/`format` in a shell, `ls`/`cat`/`sed`. Count them; each is a product or discoverability defect, never "just a habit" |
| **Round trip** | the same answer costing ≥2 calls — outline → source → usages, read → read the same file wider, a truncation steer immediately followed by the same call with a bigger cap |
| **Payload** | tokens returned and never used — whole-file reads where a section was wanted, a listing whose columns nobody read, echoed arguments, a diff on a success response |
| **Truncation near-miss** | a steer whose overflow was a few percent of the cap, so the caller always spends a second call |
| **Duplicate work** | identical tool input repeated inside one session — a re-read after an edit, a re-search with the same query, a status re-check |
| **Error round trip** | `ERROR`/`is_error` results, especially ones needing a retry with different arguments: `AmbiguousWorkspace`, `SymbolNotFound` on a hand-written id, `oldText matched 0 times`, `InvalidArgument` |
| **Speed** | a blind wait, a poll loop that only watches for an artifact, a 10-minute timeout on a 10-second command, a serial sequence that had no dependency, a cold-start cost paid per call |
| **Delegation** | subagent transcripts: what the fan-out cost in tokens versus what its report was worth, and whether the subagent used built-ins on code its parent had an MCP for |
| **Context** | `cache_read` vs `cache_creation` ratio, a session that re-primed context repeatedly, an enormous system/skill payload loaded for a one-call task |
| **Productivity** | permission denials and the retry that followed, a plan re-derived because an earlier answer was not written down, a gate the agent skipped and had to redo |
| **Accuracy** | an answer the agent acted on and later had to undo — a confident wrong result, a stale read, a claim the tool could not prove |
| **Emitted code** | the text the agent *sent* to an edit tool: a legacy construct, a sync-over-async call, an allocation on a hot path, a rule the CI format gate kills |
| **Intervention** | a user turn that corrected, re-scoped, re-ran or unblocked the agent — the extra prompt is the cost, and the tool call immediately before it is the defect |

## M5.1 — Confirm the emitted-code classes before converting them

Section C's two tables are a regex over text with no compiler behind it. Take the **top three of
each**, in count order, and do exactly one of these — naming which one in the row:

| Class section C counted | Confirm with | Lever, in this repo's ranking order |
|---|---|---|
| legacy syntax an analyzer already owns (`IDE0300`, `IDE0161`, `IDE0090`, `IDE0032`, `IDE0066`) | `analyze <file> severity=info` on a file this repo actually has | **mechanism 1** — the edit tools already run a compile gate over the changed declaration; make that gate *report* the info-severity diagnostics the new text introduced, so the agent learns at the write instead of two calls later |
| syntax the build cannot see and the ubuntu leg kills (`IDE0022`, `IDE0060`) | `cleanup verify=true fix=style` | the same mechanism, plus a `remedy:` naming the rule and the fixed form. Highest-value class in the phase: invisible locally, fatal in CI |
| `CA1305` / interpolation as a value converter | `search_regex` over `src/`, then `get_symbol_source` on one hit | a `SKILL.md` / `[Description]` row — intent is not decidable at the write path, so the lever is teaching |
| sync-over-async, sync file I/O, missing `ConfigureAwait(false)` | `analyze` on the named file; the async hard gate in `CLAUDE.md` is the specification | mechanism 1 where an analyzer owns it; otherwise a skill row naming the async gate |
| allocation classes (`Substring`/`Split`/`ToList`/`ToLower`/interpreted `Regex`) | `analyze` (`CA1859`, `CA1861`, `CA1862`, `SYSLIB1045`), else `get_symbol_source` on the member and say which path it sits on | a row **only** when the path is per-file, per-line, per-element or per-symbol — that is the allocation gate's own scope; then `performance.md` question 4 decides which policy would have stopped it |

Three rules keep this honest:

1. **A class an existing gate already catches is a workflow row, not a code row.** If `analyze` at
   `info` or `cleanup fix=all` would have named it, the defect is that the agent shipped it *to* the
   gate — so the `Tool` cell names `SKILL.md`, `CLAUDE.md` or the tool `[Description]`, and the saving
   is the rework calls from section C's `after_edit` counter.
2. **A class no gate catches, and that the write path could catch, is mechanism 1 and outranks
   everything else here.** Price it as `edit calls × P(diagnostic) × cost(analyze round trip)`.
3. **Never fix a line of C# in this command.** A confirmed class becomes a row; the row is implemented
   by `/ship-improvements`.

**Floor:** ≥5 occurrences across ≥3 sessions, **or** one occurrence of a class that CI kills, **or**
one occurrence of a class the async or allocation hard gate names explicitly. Below that, aggregate by
family into one row. **Cap:** a construct is not slow because it is old. A row that cannot name **the
path's multiplicity** — per file, per line, per element, per symbol — is a style opinion, and this
command does not log style opinions.

## M5.2 — The intervention pass: rank by what preceded it, never by the cue

This is goal `[accuracy]`, and it is the most expensive class in the corpus. The cue histogram says
*how* the user steered; the `before` histogram says *what made them*. Only the second converts. For
the top eight entries of `before`, open two occurrences and classify:

| Shape | Signature | Lever |
|---|---|---|
| **Silent no-op** | the tool answered `applied` / `changedLines=0` and nothing landed | the response must say loudly that it landed nothing — the `replace_symbol` drops-extra-members trap, and the most expensive shape because the agent *believes* the answer |
| **Unprovable answer** | `0 results`, `0 properties`, `NOT_RESOLVED` where the truth was "this tool cannot see that" | the response distinguishes "none" from "out of my reach" |
| **Wrong default** | the first call truncated, was too narrow, or omitted the field the agent needed, and the second call fixed it by argument | a default flipped, or the field folded into the first response |
| **Missing remedy** | an `ERROR` whose `remedy:` did not name the next call, so the retry guessed | the `remedy:` gains a worked example — measured lever 72% → 90% on complex parameter handling |
| **Gate breach** | the user had to name the hard gate the agent walked past | a `ToolGuard` row, or a `SKILL.md` swap-table line — never "the agent should have known" |

**"The agent should have known which tool to call" is banned as a diagnosis.** If the agent guessed
wrong, the schema, the description, the default or the `remedy:` is the defect. An intervention with
no product lever behind it is named in the report's Dropped list with its count.

Every entry in section C's trap ledger converts one-to-one, its `Expected saving` being
`count × (recovery calls + re-paid input tokens)` from the ledger's own columns. Two constraints: a
trap already carried in `CLAUDE.md`'s traps section or already closed in `IMPROVEMENTS-ARCHIVE.md` is
a **discoverability** row, not a new capability row; and a trap whose only fix is "be careful" is not
implementable and does not become a row — state it in the report so the next run re-measures it.

## M5.4 — Confirm a `[correctness]` candidate against the tool, never against the count

The three success-side ledgers **rank** candidates; they do not prove one, and each has a benign
explanation that must be excluded before a row is written — the same bar gate 7 sets for `[modern]`
and `[perf]`:

- **collateral** — take the widest offender from the `excess` histogram and ask what the extra lines
  were. A formatter run over the whole document instead of the inserted node is a defect; a diff
  counting the lines it removed is arithmetic, and the `+1` separator mode is neither. Confirm on
  the workspace: call the tool on `fixtures/FixtureSolution` with `dryRun=true` and read the diff.
  One call settles it, and a row naming no such call is not written.
- **refusal** — a refusal the **caller** caused (a hand-written documentation id, a stale anchor) is a
  `CLAUDE.md` trap and is already carried; a refusal the **resolver** caused — a correct name refused
  while a documentation id for the same symbol resolves — is a product row. The reshaped-retry ledger
  is the discriminator: a retry that succeeded under a different spelling of the same leaf proves the
  target existed all along.
- **recovery to a built-in** — name the tool that refused and the built-in pair that answered it.
  That pair **is** the missing capability, and by this repo's ranking a fallback outranks a new
  capability.

## M5.5 — The quality pass: what a green build does not show

Section E's last block counts signals, not defects. Open **two sessions** behind each non-zero line before
writing a `[quality]` row, and say which of these it was:

| Signal | Benign explanation to exclude | Lever when it is real |
|---|---|---|
| code the same session rewrote | a planned second slice, a fix a test asked for | an earlier verdict at the write: the diagnostic, the policy rule, the failing test |
| lines pasted into a second file | generated or table-driven tests | a write-time note naming the first copy; `TERSE115` covers literals only |
| an edit that removes more assertions than it adds, `never re-added later` | the tests of a removed feature went with it, or the assertions were re-added by a tool that replaces whole text | a `WARNING` on the edit, the way dropped attributes are named |
| an edit cycle that ended with no build, test or analyze | a subagent or CI verified it; the edit was documentation | the `gate` offer on the last edit of a turn, or a `Stop` hook |
| `allowErrors`, `allowPolicy`, `overwrite` | a deliberate multi-step refactor | a gate that is in the way: count which error the override was hiding, and fix that refusal |
| reverts and undos | an experiment | the answer that led the agent into the edit it had to take back |
| suppressions, skipped tests, empty catches, fixed delays, `!` | a pattern the repository already uses | a policy rule at `warn`, only when no analyzer owns it |

A quality row names the **write-time** lever. Research says guidance improves the start of a task and not the
slope, so "add a line to the rules file" is the weakest form and is not accepted on its own.

## M5.3 — The ratios that only mean anything as a trend

Record all six in M11 so the next run can compare: **interventions per session**, **edits per user
turn**, **tool calls per task cycle**, **wall minutes per task cycle**, **calls per assistant
message**, **redundant-call share**. A run where edits per user turn falls while edit volume stays
flat is a run where the agent needed more steering for the same output — a finding even when no
single tool looks bad. A goal with no rows is legitimate **only** when M11's goal ledger states what
was measured and why it came back clean.

# M3 — The trim pass: every input and every output

## M3.0 — The four streams, and who can trim each

A session pays for text in four streams. Price all four from section D before touching a format.

| Stream | Where it shows | Levers, strongest first | Where the finding goes |
|---|---|---|---|
| **Standing input** - rules files, skill and agent listings, MCP instructions, tool schemas | FIXED PREFIX, SCHEMA LOADED | deny a tool nobody calls (a bare tool name in `permissions.deny` "removes the tool from Claude's context entirely"); move task-specific rules from `CLAUDE.md` into a skill; shorten skill descriptions; unplug a server; narrow terse's own surface with `.terse.json` | this repo's files and terse's surface: a backlog row. The user's own settings: the report's **Your setup** section, never `IMPROVEMENTS.md` |
| **Tool answers** | RESULT LIFETIME | delete the call; answer by reference; answer the delta (`again`); tighten the default (`unused`, `tail`); de-frame | a backlog row per tool |
| **Other tools' answers** - `Bash`, `PowerShell`, other servers | RESULT LIFETIME, the non-terse lines | a `PostToolUse` hook may return `updatedToolOutput`, which "replaces the tool's output with the provided value before it is sent to Claude" and works for built-ins | a `terse guard` row |
| **What the agent types** - tool arguments, narration, subagent briefs | TYPED BY THE AGENT, model gap by size | a token that replays held text (`retryWith=`); a shorter anchor; a section or symbol address instead of `oldText`; a patch instead of a whole file; a brief that points at a file | a backlog row, priced in **seconds**, because typed text is also the wait |

Four questions, answered in writing for the ten most expensive lines of section D:

1. Who reads this text, and what would they do differently without it?
2. Could the reader ask for it instead of being handed it?
3. Was it already in context, and could the answer say `UNCHANGED` or print only the difference?
4. If it is advice, was it followed? A line nobody follows is cost with no benefit.

**Never trade an answer for tokens.** A trim that makes the agent call again costs more than it saved:
name the follow-up call the removed text used to prevent, and check in the transcripts that it does not
happen.

# M3, continued — every character in TerseSharp's own responses

Section A's trim ledger estimates. This phase **measures with a tokenizer**, because characters are
what a counter can see and tokens are what is paid, and the two disagree so violently that three of
the four "obvious" trims are worth nothing at all.

## M3.1 — Run the tokenizer experiment first, every time

`pip install tiktoken`, then measure the **real** widest response of each `mcp__terse-sharp__*` tool
in the corpus — take them from section A's largest-payload list, or from a live call. Never reason
about tokens from character counts.

```python
import tiktoken
o200k = tiktoken.get_encoding('o200k_base')
cl100k = tiktoken.get_encoding('cl100k_base')
def n(text, enc=o200k): return len(enc.encode(text))
```

For each candidate trim, encode the payload before and after, in **both** encodings. A trim is real
only when the saving survives both — that is the only defence available against the fact that neither
encoding is Claude's.

> **The tokenizer caveat is not a footnote, it is the calibration.** Anthropic's own documentation:
> *"Claude Fable 5 and Claude Mythos 5 use the tokenizer introduced with Claude Opus 4.7, which
> produces roughly 30 percent more tokens than models before Claude Opus 4.7 for the same text"*, and
> *"don't reuse token counts measured on a model before Claude Opus 4.7 to estimate costs"*. So a
> tiktoken figure is **directional, never absolute**: use it to rank two formats, never to assert a
> budget. Where an absolute number is needed, count it with the `/v1/messages/count_tokens` endpoint
> against the model that will actually bill. Measured against real TerseSharp responses, the
> character-to-token ratio is **4.18**, which is what makes section A's `chars // 4` a safe estimator
> and nothing more.

## M3.2 — The measured verdict table

Measured 2026-08-08 on `o200k_base`, cross-checked on `cl100k_base`, over 20-row synthetic tables
with **varied** rows (identical rows let BPE merge across lines and understate every separator cost)
and over 15 real captured TerseSharp responses, 13 591 tokens total.

| Class | Measured | Verdict |
|---|---|---|
| **Column separator: 2 spaces → 1 space** | **+3.00 tokens per row** on a 4-column table; 2-space and tab cost the same | **The single biggest format lever.** A multi-space run costs exactly **1 token**, whatever its width. One space costs zero |
| Alignment padding (`f'{x:<34}'`) | **1.00 token per padded line** | Same mechanism. Pad for a human, pay a token per line |
| Markdown pipes `\| a \| b \|` | **+4.05 tokens/row** over single-space, +0.35/cell over TSV | Never render a machine-read table as markdown |
| Absolute → workspace-relative path | **61% fewer tokens** on a path-only payload | Highest-value single change on any path-heavy response |
| JSON: minified vs `json.dumps` default | **+31%** for the spaces after `:` and `,`; `indent=2` is **+68%** | If a response is JSON, minify it |
| Header-once rows (TSV) vs minified JSON | **26% fewer** | Real, but a third of what the separator fix gives, and it carries an accuracy caveat (below) |
| Indentation | 1 space or a tab = **0 tokens**; 2+ spaces = **exactly 1 token/line**, at any depth | Depth is free. *Existence* is not |
| Thousands separators | **+1 token per group** (`1234567` 3→5) | Drop them. Digit runs already chunk at ≤3, and modern Claude tokenizes numbers right-to-left, so the commas buy no arithmetic accuracy either |
| Newline per record vs space-separated | **+0.95 tokens/record** | Usually worth paying — it is the record boundary |
| **Abbreviation** (`errors`→`err`, 20 pairs) | **19 of 20 save exactly zero**; `changed`→`chg` **costs +1** | **Banned as a proposal.** A common word is already one token |
| Identifier casing | `FileService`, `file_service`, `fileservice`, `FILESERVICE` all tie | No lever. Do not churn names for tokens |
| **Blank lines** | 8 tokens across 13 591 = **0.1%** | **Placebo. Banned as a proposal** |
| **Trailing whitespace** | 9 tokens across 13 591 = **0.1%** | **Placebo. Banned as a proposal** — but never let a payload *end* on whitespace, which is a prompt-boundary defect, not a cost one |
| Dedenting real responses | 65 tokens = **0.5%** | Marginal |
| **Collapsing internal multi-space runs** | **343 tokens = 2.5%** of all real captured output | The real long tail, and it is the same mechanism as row 1 |

A trim not in that table needs its own before/after measurement in this run. A trim contradicted by
that table is not proposed at all — and if a past run logged one, close the row as refuted.

## M3.3 — Read the widest response of every tool against the framing checklist

The verdict table prices *how* text is written. This checklist finds text that should not be there:

| Class | What to look for | How to price it |
|---|---|---|
| **Framing** | a header restating the request, an echoed argument, the tool's own name opening its answer, a closing line repeating the first | tokens × calls of that tool in the corpus |
| **Column value** | a column that is constant across records, derivable from the request, or never referenced by the *next* tool call | column tokens × record count |
| **Constant tags** | `EXACT` on a tool that can only answer `EXACT`, `(truncated=false)`, `errors=0 warnings=0` on a tool that fails loudly, `remedy:` on a success | straight from section A's ledger |
| **Verbose-only leakage** | anything the success path emits that only `verbose=true` should — still the highest-yield class in this repo | removed tokens × success calls |
| **Repeated line prefix** | every record opening with the same file, symbol or project | grouped form pays the prefix once — but see the safety rule below |
| **Plural prose** | `N results found for …` where `N` alone is unambiguous; `no matches were found` where `0` is the answer | tokens × calls |

**Safety rule, learned the hard way and non-negotiable: drop framing, never edit payload.** Folding a
shared directory prefix or hoisting a shared confidence tag by *rewriting record text* corrupts any
payload that legitimately contains that string — the exact bug that made a `get_symbol_source` of the
constant defining `EXACT` come back silently altered. Prefix hoisting is also worth only ~3.8
tokens/record against ~10 for absolute→relative, so do the safe one first.

## M3.4 — Audit the surface itself, which is paid whether a tool is called or not

1. `search_regex` over `src/TerseSharp.Server/Tools/` for `\[Description\(` with a high `maxResults`;
   sum the returned line lengths. That is the floor of what the advertised surface costs on
   **every request**. Multiply by the assistant-turn count from section A to price it.
2. **Cross it with `distinct tools per session` from section A.** That number is the case for
   *deferred* loading, and it is the 2026 industry default: a session that touches 12 tools pays for
   every other one on every request. Anthropic's Tool Search Tool measured **~85% fewer
   tokens** on a 50+ tool surface (≈77 K → ≈8.7 K, the search tool itself ~500 tokens); progressive
   loading reference numbers run to 98.7% on very large surfaces. TerseSharp already ships the
   mechanism — `--tools` profiles, `ToolGroups`, `.terse.json` — so the row is almost never "build
   deferral", it is **"the default profile advertises more than the p90 session uses"**, priced as
   `surface tokens × (1 − p90 distinct / advertised) × assistant turns`.
3. Flag every description that repeats the tool's own name, explains *how* rather than what it
   returns and which built-in it replaces, restates parameters the schema already declares, or spends
   words on a case the `remedy:` already teaches. **But do not confuse this with "shorter is better"**
   — Anthropic's guidance is to write *detailed* tool descriptions, and the measured accuracy lever
   points the other way: embedded tool-use examples took complex parameter handling from **72% to
   90%**. Cut redundancy, not information; a worked example that prevents one malformed call has paid
   for itself several times over.
4. `read_text src/TerseSharp.Server/Assets/SKILL.md headings=true`, then price each section by byte
   size. The skill is loaded whole into an agent's context.
5. **Never propose deleting a `Replaces Bash …` prefix.** `ToolCensusE2ETests` enrols the guard from
   it, so cutting it silently un-enrols the tool. Record that constraint in the row's `Rejected` cell.
6. **Schema churn is a cache row, not a wording row.** Tool definitions sit in the cached prefix; a
   reordered or dynamically-assembled schema block re-pays the whole prefix at the 1.25× write rate.
   If section A's `mid-session re-prime` is large, check that the advertised order is deterministic
   before proposing anything about description length.

## M3.5 — The counter-evidence, which caps how far this phase may go

Compression that changes *semantics* buys tokens with accuracy, and this repo would rather pay the
tokens:

- The two shape-changing classes are settled in M7.1 and cap this phase: **TOON −18% at −9pp**,
  **TRON −27% at −14pp**, **LLMLingua 71% reduction on code → 0% QA accuracy**. All three are far
  worse trades than the 26–61% available from minification, relative paths and de-framing **at zero
  semantic change**, and anything that can delete a character inside a path, an error code or an
  identifier is unsafe for tool output.
- Header hoisting is not free either: repeated per-row keys let a model attend to each row
  independently, and JSON has been measured to *beat* markdown on per-row lookup despite costing more
  tokens. Prefer it for uniform bulk records; do not apply it to a payload the agent looks things up
  in.
- The reason to trim anyway: fewer tokens is itself an accuracy win. Performance degrades
  continuously with input length well before the context limit ("context rot"), and a single
  distractor record measurably lowers accuracy — so framing removed is haystack removed, not just
  cost removed.

So the ranking for this phase: **de-frame → relativise paths → collapse multi-space runs → minify →
only then consider changing the shape of the data.**

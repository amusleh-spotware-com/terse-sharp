# Improvements backlog

Closed rows: [IMPROVEMENTS-ARCHIVE.md](IMPROVEMENTS-ARCHIVE.md).

## Open

| Finding | Tool | Proposed change | Expected saving | Rejected |
|---|---|---|---|---|
| **I978** [round trips] ship run 2026-12-04 took about 140 main-thread calls for 18 rows (~7.5 a row): planners first returned edits as report text, so 4 messages asked them to save JSON instead, and the edits of 2 planners were still read as text | `.claude/commands/ship-improvements.md` (planner contract) | ask for plan files from the start: one JSON file per tool call, tests first, plus the archive rows and changelog bullets, and check in the replay and archive scripts this run wrote | ~20 calls and ~15 000 tokens of report text per run | — |
| **I992** [cost] reopen of **I645** on its own condition: collapsing only the two-space runs whose LEFT neighbour is closed vocabulary (`qN`, `EXACT`, `HEURISTIC`, `src`, `test`, `+N`, `-N`) and never the run that ends a path, measured with `tiktoken` on 200 real responses per tool, both encodings within 0.1 point: `changed_files` 3.7%, `diff_symbols` 3.5%, `find_usages` 3.4%, `search_symbols` 2.7%, `search_text` 1.2%, `search_regex` 0.7%, `get_file_outline` 0% | `ResponseBuilder` callers of those six tools | write one space after those closed tokens where they are emitted, keep the path-terminating run that `ArgumentLine.PathOf`, `DiffSymbolService.Addressed` and `GitTools.Folded` cut on, and add the round-trip test I645 asks for (a path containing a space) | ~58 000 tokens once and ~0.6 M BIE carried a week; lever (c); read the scan's column-padding line and these tools' `carried` | the whole-response collapse stays refuted (I645): it edits payload and breaks `PathOf` |

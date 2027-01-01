# Improvements backlog

Closed rows: [IMPROVEMENTS-ARCHIVE.md](IMPROVEMENTS-ARCHIVE.md).

## Open

| Finding | Tool | Proposed change | Expected saving | Rejected |
|---|---|---|---|---|
| **I1211** [round trip] an anchor with a `...` line whose last lines end in a blank line matches nothing: `[Fact] ... }` plus the blank line below it answers `2 of the anchor's 3 lines match`, so removing a method with its blank line cost 2 refused calls and about 900 tokens in one session | `edit_text` | let the lines after `...` end in blank lines, as an anchor without `...` may, and replace them too | 1 or 2 calls for each method removed this way | — |
| **I1212** [round trip] the guard refuses a read whose file comes from a command, `cat "$(ls -t <folder outside>/*.output \| head -1)"`, as if it read the .NET tree, and offers `read_text path=" ls -t ..."`, a call that cannot work; the same `cat` with the two paths written out is allowed | the guard | read the paths inside `$( )`; when every one lies outside the tree, allow the command, and never offer a call whose path is a command | 1 call each time, seen 3 times in one session | allowing a `$( )` the guard cannot read: it may name source |
| **I1213** [payload] `cleanup` prints the same line once per project without naming one: `UNFIXED IDE0130 x21`, `x8` and `x9`, each `the fixer offered no action here` | `cleanup`, `gate` | one line per rule and reason, with the sum of the occurrences | about 40 tokens per call on this repository | — |
| **I1214** [failure] `terse call --workspace <folder>` answers `ERROR Internal: FileNotFoundException: Project file not found` and calls it a server defect, though the folder holds exactly one solution | `terse call`, `terse serve` | open the one solution of the folder, as `load_workspace discover=true` finds it, or refuse with the solutions it found | 1 call and a wrong bug report per mistake | — |

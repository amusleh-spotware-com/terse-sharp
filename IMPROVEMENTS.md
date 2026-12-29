# Improvements backlog

Closed rows: [IMPROVEMENTS-ARCHIVE.md](IMPROVEMENTS-ARCHIVE.md).

## Open

| Finding | Tool | Proposed change | Expected saving | Rejected |
|---|---|---|---|---|
| **I1156** [gap] `rename_symbol` warns about a line of the other configuration only when an inactive line names the symbol; an ACTIVE line that means another member in the other build gets no warning (left from #34) | `rename_symbol`, `change_signature` | where a file has an `#if` near the edit, bind the changed line under the other configuration too, or say that it was not checked | one silent change of meaning, rare | - |

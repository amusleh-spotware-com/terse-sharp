# Improvements backlog

Closed rows: [IMPROVEMENTS-ARCHIVE.md](IMPROVEMENTS-ARCHIVE.md).

## Open

| Finding | Tool | Proposed change | Expected saving | Rejected |
|---|---|---|---|---|
| **I1210** [speed] when a source generator makes other code after an edit, the dependent projects run it twice: once to compare and once more when the compilation is built; 20% of a type move and of a wide rename on 161 projects | the edit gate | give the compilation the trees the comparison made | about 1 s and 900 MB per such edit | - |

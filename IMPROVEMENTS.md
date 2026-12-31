# Improvements backlog

Closed rows: [IMPROVEMENTS-ARCHIVE.md](IMPROVEMENTS-ARCHIVE.md).

## Open

| Finding | Tool | Proposed change | Expected saving | Rejected |
|---|---|---|---|---|
| **I1203** [payload] `analyze changed=true` prints every policy finding in full, with the same fix sentence each time: 107 records and about 12 000 tokens after one large change, 95 of them `TERSE154`; `gate` folds them since I1190 | `analyze` | use `AdviceFold` there too; `maxResults=` counts records today, so decide whether it then counts findings or lines | about 4 000 tokens per end-of-task sweep | - |
| **I1204** [round trip] an `edit_text rows=... toPath=` call without a clear `workspace=` is refused with `AmbiguousWorkspace` and prints no token, so 17 rows (about 4 000 tokens) were sent twice; the skill says that a refused edit is held | `edit_text` | hold a row or section move like the other edits | 4 000 tokens per occurrence | - |
| **I1205** [payload] `get_symbol_source verbose=true` on a type that a source generator completes prints the generated part too: 130 lines of `LibraryImports.g.cs` for `WindowsProcesses`, about 2 500 tokens nobody asked for | `get_symbol_source` | name a generated part on one line with its length, and print it only when it is the only part | 2 500 tokens per read of such a type | - |
| **I1206** [round trip] a token holds one edit, so a plan of 14 previewed edits is landed by 14 calls, and after the second one each answer advises `pass edits=[...] with the next 2+ in ONE call`, which a replay cannot do | `edit_text`, `write_text` | let `retryWith=` take several tokens and land them as one gated change; leave the advice out after a replay | 13 calls per plan | - |
| **I1207** [memory] a server ends only the orphaned `BuildHost` processes of its own folder, so those an older installed version left behind stay after an update (I1200) | `serve`, `dotnet tool update` | also look in the sibling version folders of the tool store the server runs from | about 10 MB per orphan, and a locked old version folder | - |
| **I1208** [quality] `LoadedWorkspace.AdoptAsync` and three helpers behind it have no caller in `src` since I1184, only three tests | `LoadedWorkspace` | remove them and let the tests adopt through `MarkupFork` | about 60 lines | - |
| **I1209** [round trip] `edit_text retryWith=` with corrections for a held file and one more edit of another file is refused (`which the token does not hold`), although the held new files and the edit belong together: 12 edits of about 1 900 tokens were sent twice in one session | `edit_text` | land the edits of other paths with the held ones as one gated change | 1 900 tokens and one call per occurrence | - |
| **I1210** [speed] when a source generator makes other code after an edit, the dependent projects run it twice: once to compare and once more when the compilation is built; 20% of a type move and of a wide rename on 161 projects | the edit gate | give the compilation the trees the comparison made | about 1 s and 900 MB per such edit | - |


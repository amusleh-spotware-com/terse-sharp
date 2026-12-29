# Improvements backlog

Closed rows: [IMPROVEMENTS-ARCHIVE.md](IMPROVEMENTS-ARCHIVE.md).

## Open

| Finding | Tool | Proposed change | Expected saving | Rejected |
|---|---|---|---|---|
| **I1090** [correctness] found while testing I1080: after an external save is read, applying it to the workspace writes the same text back to the file, so its write time moves a second time; editors and build tools watching the tree see a change nobody made | `WorkspaceSync` (`LoadedWorkspace.Applied`) | take the text into the workspace without `TryApplyChanges` writing the document, or restore the write time when the bytes are unchanged | one needless file event and one re-read per external save | restoring the stamp blindly could hide a save that lands in between |

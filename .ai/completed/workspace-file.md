# Workspace file with up/down

**Status:** DONE
Plan: `.ai/plans/workspace-file.md`

## Steps
- [x] Council check: no trigger fires (additive file format and commands)
- [x] Core/Control: file model, reader, validation, tests
- [x] Control: up-state store, UpRunner/DownRunner, used-by lookup, tests with fake process starter
- [x] Tool: `up`, `down`, `add`, `remove`, `--file` on doctor and list
- [x] Doctor and services scoped by the file
- [x] Sidecar and extension: folder picker "Add AppHost...", remove, Up/Down, scoped views
- [x] README, CHANGELOG

## Notes
- Verified end to end with the real Identity sample: add, up (started), second up (reused), down (stopped), no leftovers.
- A second `up` of the same file keeps ownership of what the first one started (regression test in the CLI tests).
- Paths must be on the same drive as the file; the error says so.

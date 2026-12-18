# VS Code extension, PR 1: Control project and doctor --json
Status: IN PROGRESS (code done and tested, not pushed)
Started: 2026-12-18
Plan: `.ai/plans/vscode-extension.md` (council decision: option A)

## Steps
- [x] New `AspireWorkspace.Control` project (non-packable, no trust code, no ASP.NET/YARP)
- [x] Move `DoctorRunner`/`DoctorCheck`/`DoctorStatus`, `GatewayLock`/`GatewayLockInfo`, health path constant
- [x] Stable check ids and `fix` hints; `DoctorReport` (schemaVersion 1)
- [x] `doctor --json` (exit code unchanged)
- [x] Golden JSON test, runner id test, trust-boundary test (Control.Tests); CLI tests (Tool.Tests)
- [x] `ci.yml` verify step skips non-packable projects
- [x] README and CHANGELOG
- [ ] `status --json` (planned for PR 1 in the plan; owner narrowed this step to Control + doctor, so deferred)

## Notes
- Tests: Control 5, Tool 34, Core 35, Hosting 10, all passed. Tool package bundles `AspireWorkspace.Control.dll`.
- `ci.yml` change is not run on GitHub yet.
- Scratch: `.tmp/pack/` (gitignored) still holds a test pack.

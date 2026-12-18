# VS Code extension, PR 2: sidecar and extension v1
Status: DONE (icon and release workflow added; see vscode-release.yml)
Started: 2026-12-18
Plan: `.ai/plans/vscode-extension.md` (council record: option A, conditions 1-7)

## Steps
- [x] `AspireWorkspace.VSCode.Core` sidecar: NDJSON server, status/services/doctor/settings.get/settings.set, `changed` event (watcher + 2 s poll)
- [x] Settings editor and list projection in Control (atomic write, unknown keys kept, validation)
- [x] Sidecar tests (16) and extended trust-boundary test (covers sidecar sources and project file)
- [x] Extension scaffold (`extensions/vscode`): package.json, esbuild, tsconfig (erasable syntax), .vscodeignore
- [x] TS: fail-closed protocol parsers, RPC client, state model, URL safety, closed webview command set
- [x] TS host: status bar, services tree, doctor webview view, commands (init/trust/start in a visible terminal, stop via CLI after modal, port/domain with confirmation)
- [x] 18 node:test tests; end-to-end smoke of the real sidecar through the real TS client
- [x] VSIX builds (85 KB), `vscode-ci.yml`
- [ ] Run in a real Extension Development Host (not done; no VS Code driven here)
- [x] Icon (resources/icon.png); screenshots not made
- [x] Release workflow (vscode-release.yml); first real publish needs VSCE_PAT and the Open VSX registration

## Notes
- Deviations from the plan: gateway start is a visible terminal (not a hidden child process); port/domain are commands and doctor-view buttons, not VS Code settings (settings.json stays the single source of truth).
- `setup-node` action SHA in `vscode-ci.yml` is copied from the sibling extension repos; other action SHAs from this repo's ci.yml.

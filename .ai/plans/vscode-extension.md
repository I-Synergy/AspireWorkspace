# Plan: VS Code extension for AspireWorkspace (`vscode-extension`)

Target location after approval: `.ai/plans/vscode-extension.md` (on the branch that carries `.ai/`, see Open questions Q1). Status: OWNER ANSWERS + COUNCIL DECIDED (see Council Record at the end), no code written. Where the Council Record differs from earlier sections (stop via CLI, CI change, stats endpoint hardening, enforced no-trust-types test, fail-closed parsing), the Council Record wins.

## Context

The `aspire-workspace` CLI (init, start, stop, list, doctor, trust, untrust) is used by hand. The owner wants the same visually in VS Code, built like his sibling extensions (AIWorkspaceManager, NugetPackageManager, publisher `I-Synergy`): .NET sidecar for logic, TypeScript only for what VS Code requires.

v1 scope: status bar item for gateway state with start/stop; side-bar tree of live services; doctor checklist with `init` and `trust` buttons; settings for port and domain. Added by the owner: **v2, a graphical overview of all services and AppHosts with their links and traffic** (UniFi-topology style; reference image to follow).

## Findings (what exists)

Sibling conventions (both read):
- Repo root: `package.json` (publisher I-Synergy, `engines.vscode ^1.110.0`, `capabilities.untrustedWorkspaces.supported=false`), `esbuild.js`, `global.json` (SDK 11.0.101, rollForward disable), `Directory.Build.props` (nullable, warnings as errors, `RollForward=LatestMajor`), `Directory.Packages.props`, `.slnx`.
- `src/<X>.Core` = sidecar exe, `UseAppHost=false`, published framework-dependent to `dist/core` (`npm run build:core`), started as `dotnet dist/core/<X>.Core.dll`. Protocol = NDJSON request/response over stdio (`Protocol/NdjsonServer.cs`, `RpcRequest/Response/Error`), TS client in `VSCode.Common/rpc`, `Host/core-process.ts` (lazy singleton, "unavailable" error instead of crash).
- `src/<X>.VSCode.Common|Host|Webview` = TypeScript (esbuild, Lit webview). Tests: node:test / vscode-test for TS, `dotnet test` for C#.
- Release: `release.yml` on push to `main`, version `YYYY.1MMdd.1HHmm` set via `npm version` at build time, `vsce publish` (secret `VSCE_PAT`) + `ovsx publish --trusted-publishing` (environment `production`), annotated tag without `v`, GitHub Release. `ci.yml` / quality gate on PRs. VSIX size check (<16 MB).

This repo (read on branch `feature/initial-implementation`; **this worktree is based on `007563d` and contains only README.md**):
- `AspireWorkspace.Core` is the shared contract (settings, endpoint directory reader, certificate store, `ProcessLiveness`, `WorkspaceHttp`).
- `DoctorRunner`, `DoctorCheck`, `DoctorStatus`, `GatewayLock`, `GatewayLockInfo`, `ListRow`, trust flow are **`internal` in `AspireWorkspace.Tool`**, and the Tool references ASP.NET + YARP. A sidecar cannot reuse them without moving code.
- `list --json` exists (array of `ListRow`, no schema version). `doctor` is text only. There is no machine-readable gateway status; `gateway.json` (pid/start/port) exists on disk.
- `trust`/`init --trust` confirm interactively (`TrustFlow`); `stop` kills the pid from `gateway.json`.

## Architecture

```
VS Code (TypeScript shell)            .NET sidecar (AspireWorkspace.VSCode.Core)       CLI / system
 activation, status bar, TreeViews,    NDJSON over stdio, reuses AspireWorkspace.Core   aspire-workspace (tool)
 commands, settings, webview shell  <-> + AspireWorkspace.Control (new, shared)      <-> gateway process, trust store
```

### What is .NET (sidecar `AspireWorkspace.VSCode.Core`, framework-dependent, `dist/core`)
- Reads state directly from Core: endpoint directory (live services, active vs fallback), settings, gateway lock/info, certificate status.
- Runs doctor in-process via the shared library (below), returns typed checks.
- Watches the endpoint directory (FileSystemWatcher + liveness poll, same cadence as the gateway) and **pushes** change notifications to the shell; the shell does not poll.
- Reads/writes `settings.json` (port, domain) through Core `SettingsFile`.
- Launches/stops the gateway process and the mutating commands (see Safety). No parsing of CLI text anywhere.

### What is TypeScript (only what VS Code requires)
Activation, `contributes` (views, commands, settings schema, menus), status bar item, TreeDataProviders, `vscode.env.openExternal`, confirmation modals (`showWarningMessage` modal), terminal for interactive commands, webview shell for the graph (v2), RPC client + sidecar process manager (copied pattern from siblings' `rpc-client.ts`/`core-process.ts`). No business logic in TS.

### Why a sidecar over parsing the CLI
Typed contract, push events, one place for logic, same pattern as the two sibling extensions. CLI stays the human/scripting surface.

### Required changes in this repo (propose; all additive)
1. **New shared project `AspireWorkspace.Control`** (`IsPackable=false`, internal library, no ASP.NET dependency): moves `DoctorRunner`/`DoctorCheck`/`DoctorStatus`, `GatewayLock`/`GatewayLockInfo`, status/list DTOs out of Tool. Tool and sidecar reference it. Gateway/YARP code stays in Tool. `GatewayHost.HealthPath` const moves too. Behaviour-preserving refactor, existing 77 tests stay green.
2. **Machine-readable CLI contract** (needed because the CLI is also scripted and because tool/extension versions will skew):
   - `list --json`: keep the array shape (existing consumers), wrap nothing; add fields only additively.
   - New `doctor --json`: `{ "schemaVersion": 1, "ok": bool, "checks": [ { "id", "name", "status": "ok|warning|failed", "detail", "fix": "init|trust|start|null" } ] }`. Stable `id` per check (today only the display name exists); `fix` lets the UI show the right button without string matching. Exit code unchanged (1 on failed).
   - New `status --json`: `{ "schemaVersion": 1, "gateway": { "running", "pid", "port", "startUtc" }, "domain", "port", "crlPort", "directory", "ca": { "exists", "notAfter", "trusted" } }`.
   - `--version` output usable for compatibility check; the sidecar reports its own `contractVersion`, the shell warns when tool contract < extension minimum.
   - Contract tests in `AspireWorkspace.Tool.Tests` pin the JSON shape (golden files).
3. Version skew rule: extension needs a tool with `contractVersion >= N`; shell shows "Update tool" prompt otherwise (`dotnet tool update -g AspireWorkspace.Tool`, run only after confirmation).

### Safety rules (hard requirements, from the owner's rules)
- The extension never adds a certificate to a trust store, edits hosts, or touches the firewall silently. `trust`/`untrust`/`init --trust` always run as the real CLI command **in a visible VS Code terminal** so the CLI's own prompt (CA subject, thumbprint, scope, y/N) is what the user answers. The sidecar has no code path to `ICaTrustStore.Add`. The extension never passes `--yes`.
- `init` (creates certs in the user profile) runs the same way (terminal, CLI confirms), not in-process.
- `start`: spawns `aspire-workspace start` as a child the extension owns (output channel); records its pid. `stop` only kills a gateway the extension started in this session; for a foreign gateway (found via `gateway.json`) it asks in a modal first, naming the pid, then calls `aspire-workspace stop`.
- Settings write: changing port/domain edits `settings.json` (shared by every AppHost and the gateway) only after a modal that says so; warns when an environment variable overrides the value (env beats file), and that a domain change creates a new CA that must be trusted again and that a running gateway must be restarted.
- Webview: strict CSP + nonce, no remote content, no eval. `untrustedWorkspaces.supported=false` like the siblings.
- Open-in-browser uses the stable URL (default) or the direct URL; nothing else is launched.

## Features

### v1
| Feature | Source | Notes |
| --- | --- | --- |
| Status bar `$(server) Gateway :443` / `stopped` / `unhealthy` | sidecar `status` + watcher | click = start/stop quick pick; warning color when doctor has failures |
| Services tree (view container "Aspire Workspace") | `list` data via sidecar | group by service name; children: stable URL, direct https/http, AppHost pid, active vs fallback; inline "Open stable URL", context "Open direct URL", "Copy URL" |
| Doctor view | `doctor` via sidecar | **webview** (owner decision, like the siblings' full-page UIs, Lit + esbuild, same webview shell as the v2 map): checklist with ok/warning/failed icons and detail text, buttons Refresh, Run init, Run trust, per-item button from the `fix` field; strict CSP + nonce; init/trust buttons post a message to the host, which opens the terminal (webview never runs anything itself) |
| Settings | `aspireWorkspace.port`, `.domain`, `.toolPath`, `.autoStartGateway` (default false) | port/domain mirror `settings.json` (see Safety); `toolPath` default `aspire-workspace` on PATH |
| Tool discovery | sidecar | tool missing -> view shows "Install" button (`dotnet tool install -g AspireWorkspace.Tool` after confirm) |

### v2: graphical overview (new, owner request)
A webview panel "Workspace map": nodes = AppHosts (grouped box) containing their services; edges = "service A calls service B"; edge/node styling shows traffic (requests/s, error rate), like a UniFi topology. Live-updating (sidecar push). Click a node = open URL / show details. Layout via a graph library in the webview (candidate: Cytoscape.js or d3-force; decide with the reference image).

**Reference (owner's UniFi topology screenshot)**: dark theme, left-to-right hierarchy with orthogonal (elbow) connectors, root on the left, branches to the right; every node shows a small icon, name and `down/up` rates beneath it; line thickness and brightness follow traffic; junction dots where branches split; very wide tree is pan/zoomable.
Mapping: root = the gateway (`https://*.dev.localhost`, port, health), level 1 = AppHosts (pid, start time), level 2 = services (stable name, status dot, `req/s` and error rate instead of Mbps). Line width/color = req/s, red tint on 5xx. Declared service-to-service references (`orders -> identity`) are drawn as a secondary, thinner dashed overlay, because a call graph is a DAG, not a tree. Same name running in two AppHosts = active node plus a dimmed fallback node. Layout: hierarchical LR with orthogonal routing (candidate: ELK.js `layered`, or d3-hierarchy + manual elbows; SVG rendering, pan/zoom, collapsed AppHost groups). Colors come from VS Code theme variables (`--vscode-*`) so it follows light/dark instead of hard-coding the UniFi dark look.

**Where do edges and traffic come from? Today neither exists.**
- *Declared edges*: `ReferenceWorkspace("identity")` is known inside the AppHost when it runs; the entry JSON does not record it. Add an optional `references: ["identity", ...]` array to `ServiceEntry` (additive, old readers ignore it; tests for round-trip with and without it). Covers the static map for free, no runtime cost.
- *Observed traffic per service*: the gateway sees every request by host. Add an in-memory counter per service (requests, status class, bytes, latency histogram) exposed on a new loopback-only endpoint `GET /__workspace/stats` (next to `/__workspace/health`); the sidecar polls it every 1-2 s. No payload/URL/header logging, counters only.
- *Observed traffic per edge (A to B)*: **not in scope** (Q5). The gateway cannot know the caller; edges are only the declared references. A caller header can be reconsidered later; it would be spoofable and .NET-only.
- Security note: stats endpoint is loopback only like the rest; it exposes names and counts, no content. Caller header is advisory (spoofable by any local process) and must be labelled as such. This changes the gateway's exposed surface slightly (new endpoint) and the entry format (additive).

## Repo layout

Recommendation: **inside this repo**, under `extensions/vscode/` plus two .NET projects in `src/`:

```
src/AspireWorkspace.Control/            new shared internal lib (doctor, gateway lock, status, DTOs)
src/AspireWorkspace.VSCode.Core/        sidecar exe (NDJSON server, handlers)
extensions/vscode/                      package.json, esbuild.js, tsconfig, .vscodeignore, README, images
  src/host/  src/common/  src/webview/  (same split as the siblings, in one package)
tests/AspireWorkspace.VSCode.Core.Tests/
.github/workflows/vscode-release.yml    path-filtered, separate from the NuGet ci.yml
```

Why in-repo (differs from siblings, which are standalone repos): the sidecar must use `AspireWorkspace.Control`/`Core` internals via ProjectReference, the CLI JSON contract and the extension change in one PR, and a separate repo would need those libraries published as NuGet packages with a public API we do not want to freeze. Cost: two release streams in one repo (tag prefix `vscode-<version>` so it cannot collide with the NuGet tags `yyyy.1MMdd.1HHmm`), CI path filters, node toolchain next to a pure .NET repo. Alternative: separate repo `I-Synergy/AspireWorkspaceVSCode` consuming `AspireWorkspace.Core` from NuGet, with doctor/gateway-lock re-implemented or Core extended (public API growth). Owner decides (Q2).

## Packaging and publishing
- `vsce package --no-dependencies`; sidecar published framework-dependent (`dotnet publish ... -c Release -o dist/core`, `UseAppHost=false`), launched `dotnet dist/core/AspireWorkspace.VSCode.Core.dll`; requires a .NET runtime on the machine (the user already has one for the tool; extension checks and explains).
- Gateway is **not** bundled: it is the `AspireWorkspace.Tool` package (ASP.NET + YARP, version-coupled to AppHosts). VSIX stays small.
- Release workflow mirrors siblings: build number `YYYY.1MMdd.1HHmm`, `npm version --no-git-tag-version`, quality gate, VSIX size check, `vsce publish` (`VSCE_PAT`), `ovsx publish --trusted-publishing` (environment `production`, registered per workflow filename `vscode-release.yml`), annotated tag `vscode-<version>`, GitHub Release. Runs only on changes under `extensions/vscode/**`, `src/AspireWorkspace.VSCode.Core/**`, `src/AspireWorkspace.Control/**`, `src/AspireWorkspace.Core/**`.
- Never push/publish without explicit instruction (owner rule); first publication needs a PAT (namespace I-Synergy exists already for the siblings).

## Testing strategy
- C#: `dotnet test` per project (never `--nologo`; builds with `MSBUILDDISABLENODEREUSE=1 -nodeReuse:false -p:UseSharedCompilation=false`). Unit tests for handlers with a temp endpoint directory (existing `TempDirectory` helpers), NDJSON protocol tests (request/response/error/timeouts), contract golden-file tests for `list/doctor/status --json`, watcher debounce test, moved doctor tests stay in Tool.Tests/Control.Tests.
- TS: `node --test` for pure logic (tree model mapping, status-bar state machine, RPC client against a fake sidecar); `@vscode/test-electron` smoke test (activate, views registered, commands exist) in CI on Windows + Ubuntu.
- Safety tests: a test asserts the sidecar assembly has no reference path to `ICaTrustStore`/`Add` and that `trust`/`init` commands only open a terminal with the expected command line (no `--yes`).
- Manual verification script: run `scripts/Run-Sample.ps1`-style setup (two sample AppHosts, gateway on 8443), open the extension in the Extension Development Host, verify tree, status bar, doctor, start/stop. Nothing is added to any trust store during tests.

## Council check (`.ai/reference/council.md`)
Triggers evaluated: (1) alters established architecture/project structure/technology choice: **fires** (new project `Control`, moving internals out of Tool, adding TypeScript/Node to a pure .NET repo, in-repo vs separate repo); (2) breaks a public contract: additive CLI JSON, additive entry-JSON field, new gateway endpoint: does not break, does not fire on its own; (3) existing security posture: **fires for v2** (new gateway stats endpoint, a UI that launches `trust`); v1 applies the documented "trust only on explicit command" pattern. Conclusion: council convened and decided (record at the end of this file). Proposed seats: Design (`architect`), Security (`security`), Feasibility (`developer`), Verifiability (`tester`), Rules (`reviewer`); decision record to `.ai/` after the verdict, dissent verbatim.

## Phasing
1. Contract + refactor in this repo: `AspireWorkspace.Control`, `doctor --json`, `status --json`, golden tests. (PR 1, no extension yet.)
2. Sidecar + extension v1 (status bar, services tree, doctor view, settings, safety flows). (PR 2)
3. Release workflow + first Marketplace/Open VSX publication (on instruction). (PR 3)
4. v2 map: `references` in entries, gateway counters + `/__workspace/stats`, webview graph. (PR 4+, after council.)

## Risks
- Version skew between tool, hosting package and extension: mitigated by `schemaVersion`/`contractVersion` and a clear "update tool" prompt.
- Gateway on port 443 needs privileges on Linux/macOS; start failure must show the CLI's message (port taken, `ASPIRE_WORKSPACE_PORT=8443`). Extension is Windows-tested only at first, like the product.
- Windows process kill semantics and orphaned gateways when VS Code closes: setting decides whether a gateway started by the extension is stopped on exit (default: leave running, since AppHosts depend on it).
- Settings.json is shared state: concurrent edits by the CLI/another VS Code window; write atomically and re-read before write.
- Edges are declared references, not observed calls; label them so in the UI.
- Graph on many services: layout cost and noise; cap/zoom/filter by AppHost.
- Two release streams in one repo can confuse tags/versions (prefixed tags mitigate).
- Worktree base mismatch (below).

## Decisions (owner, answered)
- **Q1** Branch: plan and work live on `vscode-extension`, cut from `feature/initial-implementation` (HEAD e88f836). Nothing pushed.
- **One extension (owner)**: v1 (status bar, services tree, doctor) and v2 (workspace map) ship in **one** extension: one `package.json`, one VSIX, one Marketplace/Open VSX listing, one sidecar. v1/v2 are delivery phases (PRs), not separate extensions; the map is a command/view inside the same extension and shares the webview shell with the doctor view.
- **Q2** Repo: **in this repo** (`extensions/vscode/`, `src/AspireWorkspace.Control`, `src/AspireWorkspace.VSCode.Core`).
- **Q3** Doctor view: **webview**. Consequence: the webview shell (CSP, nonce, Lit, message protocol host<->webview) is built in PR 2 and reused for the v2 map.
- **Q5** Traffic (v2): **per service only**. Gateway counters per service via `/__workspace/stats`; edges are the declared `references` only. **No `X-Workspace-Caller` header**, no change to `WorkspaceHttp`.
- **Q6** Publish to **both** VS Code Marketplace and Open VSX (trusted publishing for Open VSX).
- **Q4** (not asked, default taken, owner may override): port/domain write `settings.json` after a confirm modal that names the shared effect and any env override.
- **Q7** (not asked, default taken): run the council once, after this plan is accepted and before PR 1 (see Council check; with Q5 decided the v2 security surface is smaller: stats endpoint only).

## Open questions
- None blocking. Optional: should `autoStartGateway` ever default on? (default off).

## Verification of this plan's later implementation
`dotnet test` per project; TS unit + vscode-test smoke; golden JSON tests; manual run with the sample AppHosts in an Extension Development Host; VSIX built and size-checked; confirm no trust store, hosts or firewall change occurred (certutil/registry unchanged, only on explicit `trust` in the terminal).

## Council framing (Phase 0, written before any seat ran)

**Decision question:** How should the single AspireWorkspace VS Code extension be structured so that it shows gateway state, live services, a doctor checklist and (later) a service map, and can start/stop the gateway and launch init/trust, given that the doctor and gateway-lock logic is currently `internal` to `AspireWorkspace.Tool`?

**Constraints:** one extension (one VSIX, one listing); mostly .NET with TypeScript only where VS Code requires it, like the sibling extensions `D:\Projects\Github\AIWorkspaceManager` and `D:\Projects\Github\NugetPackageManager`; the extension must never change a trust store, hosts file or firewall silently, trust/init keep their own confirmation; builds use `MSBUILDDISABLENODEREUSE=1 -nodeReuse:false -p:UseSharedCompilation=false`, `dotnet test` per project without `--nologo`; nothing is pushed or published without instruction; the CLI stays usable by hand and by scripts; the v2 map needs per-service request counters from the gateway and declared service references in the endpoint entries.

**Known options:** (A) a .NET sidecar that references a new shared internal library extracted from the Tool, plus additive `--json` CLI outputs, all in this repo; (B) a .NET sidecar that only shells out to the `aspire-workspace` CLI and parses its `--json` outputs, all in this repo; (C) a separate repository whose sidecar uses `AspireWorkspace.Core` from NuGet and the CLI `--json` outputs; (D) another option a seat prefers.

**Deadline:** none.

# Council Record — vscode-extension-structure

**Status:** DECIDED
**Date:** 2026-12-18
**Trigger:** alters an established architecture decision (new project, internals moved out of the Tool, TypeScript/Node added to a .NET repo, in-repo vs separate repo); v2 adds a gateway endpoint (exposure surface).
**Decision question:** see "Council framing" above, verbatim.
**Seats** (each a separate invocation, briefed with question and constraints only; one cross-examination round; chair held no seat; run as `general-purpose` agents because this session has no dedicated architect/security/... agent types): Design, Security, Feasibility, Verifiability, Rules.

## Positions
| Seat | Position (summary) | Confidence |
| --- | --- | --- |
| Design | Refined A: new non-packable shared library, Tool and sidecar reference it, `--json` for scripts only | medium-high |
| Security | B (CLI only, no trust code in the extension process); accepts A only with an enforced "sidecar cannot reach trust Add/Remove" test; adopts golden JSON tests and fail-closed parsing | medium-high |
| Feasibility | A with a new non-packable library; B cheaper start; C most expensive; flags `ci.yml` pack-count check and a separate release workflow | medium-high |
| Verifiability | B plus golden-file JSON contract tests; A second; C least verifiable | medium |
| Rules | A (prefers reusing Core or a sibling project; B fallback); after cross-exam: A with Trust folder excluded, trust/init only via CLI terminal, golden tests | medium |

## Facts checked by the chair after the seats reported
- `.github/workflows/ci.yml` "Verify packages" requires one `.nupkg` per `src` csproj with `lib/net10.0` and `lib/net11.0`; Build/Test/Pack loop over every csproj in `src/` and `tests/`. A new non-packable `src` project therefore **fails CI** unless the verify step is changed (Feasibility was right). Editing the step's content does not touch the OIDC binding, which is bound to the file name `ci.yml`.
- `DoctorRunner` uses Core types, `GatewayLock` and the constant `GatewayHost.HealthPath` (Tool.Gateway); `GatewayLock` uses only Core types. The extraction set is therefore small and has no Kestrel/YARP/System.CommandLine dependency once `HealthPath` moves.
- Only `list` has `--json` today.

## Decision
Build **option A**, with these binding conditions:
1. New project `AspireWorkspace.Control` (`IsPackable=false`, no ASP.NET/YARP/System.CommandLine, **no trust-store types and not the `Trust/` folder**). It holds `DoctorRunner`/`DoctorCheck`/`DoctorStatus`, `GatewayLock`/`GatewayLockInfo` (read side), the list projection and the `HealthPath` constant. Tool and the sidecar reference it. Not placed in `AspireWorkspace.Core` (it would widen the public NuGet surface).
2. **Enforced boundary**: an architecture test fails the build if `AspireWorkspace.Control` or `AspireWorkspace.VSCode.Core` references `ICaTrustStore`, `WindowsCurrentUserCaTrustStore` or any `X509Store` write API (reference/API scan).
3. **All state-changing actions are the real CLI**: `trust`, `untrust`, `init` in a visible VS Code terminal, never `--yes`; `start` spawned as `aspire-workspace start`; `stop` always via `aspire-workspace stop` (one pid+start-time liveness check, a modal first for a gateway the extension did not start). The sidecar only reads.
4. **`--json` stays additive and is covered by golden-file tests** (`list`, new `doctor --json`, new `status --json`). The extension **fails closed**: a parse error, unknown `schemaVersion` or exit-code mismatch shows "unknown", never "healthy". The sidecar reads through the shared library, not by spawning the CLI per poll, so there is no per-poll process cost.
5. **CI change** (part of PR 1): the `ci.yml` verify/pack steps skip projects with `IsPackable=false` (keep the file name `ci.yml`). The extension gets its own `vscode-release.yml`; tag prefix `vscode-`.
6. **Stats endpoint (v2)** per Security: loopback only, counters only, no CORS, rejects requests whose `Host` is not `127.0.0.1`/`[::1]` (DNS-rebinding defence; unlike `/__workspace/health` it is not served on the proxied `*.dev.localhost` names). The `references` field is validated, size-capped and never used for routing.
7. Webview (doctor + map): strict CSP + nonce, all names/URLs from the endpoint directory treated as untrusted and escaped, host<->webview messages are a closed enum with no free-form arguments that reach spawn/kill.

## Rationale
- Adopted: Design (typed shared logic, library non-packable); Feasibility (CI pack check, separate workflow, extraction is small); Security (CLI is the only mutating path, enforced no-trust-types test, stats endpoint hardening, fail-closed); Verifiability (golden JSON tests, adopted as mandatory); Rules (library holds no Trust folder, trust only via terminal CLI; Rule 12 satisfied: existing types are moved, not duplicated).
- Rejected: **B as the primary design**: a CLI-only sidecar makes a text/JSON contract the data path, costs a process spawn per refresh, and cannot carry the push updates and counters the v2 map needs without growing the CLI into an API; its genuine advantage (no trust code in the extension process) is retained by conditions 2 and 3. **C (separate repo)**: unanimously weakest; v2 needs coordinated changes in gateway, Core entries and sidecar. **Rules' variant "put it in Core"**: Core is the published contract of AppHosts and clients; Design and Feasibility showed it would widen a public API.

## Recorded dissent (verbatim)
> **Security:** My position is unchanged: B, with golden-file JSON contract tests and fail-closed parsing added. If the group goes with A, my condition is the enforced no-trust-types test above.
> **Verifiability:** Drift is only silent if no golden tests exist. A golden test per `--json` output makes drift fail `dotnet test`. A shared library lets a rename compile cleanly on both sides while the CLI output changes, and scripts that parse that output would break anyway.
> **Rules:** I do not change it. A stays my first choice ... I treat B as acceptable v1 if the extraction is large or the ci.yml pack check cannot be satisfied. (Rules held A; its Core-reuse variant was rejected; its fallback condition about the CI check is addressed by condition 5.)

Security's and Verifiability's conditions are built into the decision (conditions 2, 4); their dissent against A itself remains unresolved and is recorded, not absorbed.

## Reopen conditions
- Extracting `DoctorRunner`/`GatewayLock`/list projection into `AspireWorkspace.Control` needs more than about 200 lines of churn beyond file moves, or pulls in any Kestrel/YARP/System.CommandLine/trust type → reconvene (expect B for v1).
- The architecture test (condition 2) cannot be made to fail on a deliberate trust-API reference → reconvene.
- Two `--json` contract breaks slip through CI within one release cycle despite golden tests → reconvene.
- The v2 counters cannot be served under condition 6 (loopback-only, Host-checked) → drop live counters from v2 and reconvene on the map.
- The owner decides to ship the extension and the tool on independent release trains → reconsider C.

## Escalation
None needed: the chair decided on the merits; the dissent is recorded above. Owner may still override the decision.

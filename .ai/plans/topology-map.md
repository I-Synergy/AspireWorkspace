# Plan: v2 workspace map (topology view)

Status: APPROVED by the owner (defaults accepted); PR 1 built (branch worktree-topology-pr1), PR 2 built on top of it (branch topology-pr2), PR 3 on top of that (branch topology-pr3); none pushed yet. Parent plan: `vscode-extension.md` (section "v2: graphical overview", decisions Q5, condition 6 of the council record). Nothing here changes a decision the council or the owner already made.

## Goal
A webview "Workspace map" in the existing extension: gateway on the left, AppHosts next, services on the right, links between services, and live traffic per service (UniFi-topology style, reference image in the parent plan). It follows the VS Code theme colours.

## Already decided (do not reopen)
- One extension, shared webview shell with the doctor view (strict CSP, nonce, closed message enum).
- Traffic is **per service only**: gateway counters via `/__workspace/stats`. Edges are the **declared `references` only**. No `X-Workspace-Caller` header, no change to `WorkspaceHttp`.
- Stats endpoint: loopback only, counters only, no CORS, rejects a `Host` that is not `127.0.0.1`/`[::1]`, not served on the proxied `*.dev.localhost` names. `references` is validated, size-capped and never used for routing.
- The sidecar only reads. The map never starts, stops or trusts anything by itself; its buttons post a closed message that the host maps to existing commands.
- Reopen condition: if the counters cannot be served under these rules, drop live counters and reconvene.

## Data model (additive)
1. **Entry JSON** (`ServiceEntry`, Core): new optional `references: string[]` (service names this service declares it calls). Missing = empty, so old readers/writers keep working. Validation: DNS-label names, at most 32, ignored when invalid. Written by Hosting: `ReferenceWorkspace(name, ...)` records `name` against the referencing resource, and `PublishToWorkspace` writes the collected list into that resource's entry (the order of the two calls must not matter, so the registry keeps the list and the entry is rewritten when either happens). To check while building: how `WorkspaceRegistry` rewrites entries.
2. **Gateway counters** (Tool/Gateway): a small middleware in front of the proxy counts, per service name resolved from the `Host`: total requests, 5xx responses, and a rolling window (last 60 s in 1 s buckets) so the stats can report req/s and error rate. Memory is bounded by the number of services (names come from the route table, never from the request).
3. **`/__workspace/stats`** (loopback, Host-checked): `{ schemaVersion: 1, windowSeconds: 60, services: { "<name>": { requests, errors, perSecond, errorRate } } }`.
4. **Sidecar** (`VSCode.Core`): `map.get` returns the graph the webview draws: gateway (port, health), AppHosts (pid, start), services (name, URL, status, counters, declared `references`, fallback flag for a name running in two AppHosts). It reads the directory through Control and the stats from the gateway port in the gateway lock; no stats (gateway down or old gateway) means "no traffic data", never an error. Fail closed on a bad `schemaVersion`.

## Webview
- Layout: left-to-right tree, gateway to AppHosts to services, orthogonal (elbow) connectors, junction dots. Declared references drawn as thinner dashed lines. Line width and brightness follow req/s, a red tint follows the error rate.
- Own small layout (three fixed levels, so a column layout with elbow routing is enough) rendered as SVG, pan and zoom, collapsible AppHost groups. This avoids a graph library (ELK.js would add well over a megabyte to a 125 KB VSIX).
- All names and URLs are untrusted strings (escaped, `textContent`). Colours only from `--vscode-*` variables.
- Click a service = open its URL (existing `openExternal` path); right-side details panel; Refresh button. Updates by polling every 2 s while the panel is visible, stopped when hidden.

## PR split (each on its own branch from `main`, owner merges)
1. **References + stats** (.NET only): `ServiceEntry.references`, Hosting writes it, gateway counters and `/__workspace/stats`, tests (entry round trip including old files, counter window maths, Host check rejects `localhost` and a proxied name, `references` validation). CHANGELOG, README.
2. **Sidecar `map.get`** plus protocol/parse tests (TypeScript parser fails closed).
3. **Webview map** (layout, rendering, panel command `aspireWorkspace.openMap`, view title button), tests for layout and parsing, README and CHANGELOG, and a manual click-through by the owner (I cannot type into VS Code).

## Verification
- .NET tests per project, TypeScript `tsc` and `node --test`, the architecture test (`TrustBoundaryTests`) must still pass.
- Real run: the two samples through the gateway (`consumer` declares a reference to `identity`), generate some requests, check the stats endpoint with curl and that a request with `Host: identity.dev.localhost` to `/__workspace/stats` is refused.
- Council: the security-relevant parts (stats endpoint, `references`) are already covered by the recorded decision, so no new council unless an implementation detail would loosen a condition.

## Open points with my default (owner can change)
1. Traffic shown as req/s and error rate over the last 60 s. Default: yes.
2. Refresh by polling every 2 s (simple, no push channel). Default: polling.
3. Own SVG layout instead of ELK.js. Default: own layout.
4. Release: the map ships with the next automatic release after PR 3 merges.

## Notes from building PR 2
- The stats endpoint wants `Host: 127.0.0.1`, but the gateway certificate is for `*.<domain>`. SocketsHttpHandler takes the TLS name from the Host header, so the usual trusting handler rejects it (`RemoteCertificateNameMismatch`). `GatewayStatsClient` therefore validates itself: chain to the workspace CA as the only root, the leaf must be `*.<domain>`, only the name-mismatch error is tolerated. Tested with a foreign CA and a wrong domain.
- `map.get` reads the counters on every call (2 s timeout); the poll interval of PR 3 decides the load.

## Notes from building PR 3
- Layout is a pure module (`src/common/map-layout.ts`, tested without a browser); the renderer (`src/webview/map.ts`) only draws it as SVG with text nodes and presentation attributes, so the strict CSP (no inline style attributes) holds.
- Found while looking at it: `setPointerCapture` on `pointerdown` retargets the click away from the node, so selecting did nothing. The pointer is captured only once a drag really starts.
- Not verified in a real VS Code window (the editor only accepts clicks from me): the panel, command, toolbar button and the 2 s polling. The rendering and interaction were checked in a browser with a stub of the VS Code API and a dark theme variable set.

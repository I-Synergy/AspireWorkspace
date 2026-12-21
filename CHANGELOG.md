# Changelog

All notable changes are documented here. Versions are date based (`yyyy.1MMdd.1HHmm`) and assigned by the release workflow.

## Unreleased

* One Start and one Stop: `aspire-workspace up` also starts the gateway (kept alive after `up` ends) and `down` stops it again when `up` started it and nothing else uses it; `down` now also stops the AppHost process that the Aspire CLI took over from `dotnet run`. In the VS Code extension the separate gateway buttons are gone: one play button starts everything, one stop button stops everything.

### Added

* `samples/MauiSample`: a Windows .NET MAUI app (.NET 11) and an HTTPS-only API in one AppHost. The app calls the API through Aspire service discovery and through the stable workspace name and shows both results. Not part of the solution or CI.

* `AspireWorkspace.Core`: per-process endpoint directory (`<name>/<pid>.json`, atomic writes, liveness by pid and start time), settings (environment, `settings.json`, defaults), stable URL builder that omits port 443, name-constrained development CA with a `*.<domain>` leaf and a local CRL, and `WorkspaceHttp.CreateTrustingHandler`.
* `AspireWorkspace.Hosting`: `PublishToWorkspace`, `ReferenceWorkspace` (`StableName`, `Direct`) and `WithWorkspaceEnvironment`.
* `AspireWorkspace.Tool`: the `aspire-workspace` tool with `init`, `start`, `stop`, `list`, `doctor`, `trust` and `untrust`, and the YARP gateway (host routes, newest live entry wins with fallbacks, loopback-only listeners and destinations, health endpoint, graceful 404, CRL endpoint).
* `aspire-workspace doctor --json`: machine-readable report with `schemaVersion`, stable check ids and a `fix` hint per check (pinned by a golden test).
* `aspire-workspace status [--json]`: read-only gateway, settings and CA snapshot (pinned by a golden test).
* Internal, unpublished `AspireWorkspace.Control` project (doctor checks and gateway lock, moved out of the tool; bundled into it). It contains no trust-store code, enforced by a test. Groundwork for the VS Code extension.
* VS Code extension (`extensions/vscode`, not published yet): status bar item with start/stop, services view with open-in-browser, doctor checklist webview with `init`/`trust`/`start` buttons, and port/domain editing with confirmation. A .NET background process (`AspireWorkspace.VSCode.Core`, NDJSON over stdio) reuses Core and Control; every state-changing action is the real CLI in a visible terminal.
* Workspace file (`aspire-workspace.json`): `aspire-workspace add`, `remove`, `up` and `down`, and `--file` on `list` and `doctor`. `up` reuses a running AppHost of the same name; `down` stops only what its own `up` started and names other projects that use it. The VS Code extension gets **Add AppHost...** (folder picker), **Up**, **Down** and views scoped to the file.
* `vscode-release.yml`: publishes the extension to the Marketplace and Open VSX from `main` (date based version, `vscode-` tags, VSIX size check, GitHub Release with the VSIX attached). Extension icon.
* `vscode-ci.yml`: typecheck, tests and VSIX packaging for the extension.
* Groundwork for the workspace map: entries carry an optional `references` list (filled by `ReferenceWorkspace`, informational only), and the gateway counts requests and 5xx responses per service and serves them at `/__workspace/stats` (loopback address only, never on a service name).
* VS Code sidecar: `map.get` (optionally scoped by `{ file }`) returns the data for the workspace map: gateway, AppHosts, services with their declared references and, when the gateway answers, traffic per service. Without a running or answering gateway the traffic is simply absent. The extension parses it fail-closed (`parseMap`). Read-only; the certificate of the gateway is accepted only when it chains to the workspace CA and is the workspace wildcard.
* VS Code extension: **Open Workspace Map**, a topology view (gateway, AppHosts, services) with declared calls as dashed lines and traffic per service as line width and colour, details per service, foldable AppHosts, pan and zoom. Refreshes every 2 s while visible. The webview can only ask to refresh or to open or copy a service's stable URL by name.
* Samples (Identity and Consumer AppHosts) and `scripts/Run-Sample.ps1`.
* CI with trusted publishing to nuget.org.

### Fixed
* The Doctor and map webviews showed nothing but their initial text in current VS Code versions: the sender check compared `event.source` with `window.parent`, which is no longer the frame that relays host messages. The check now trusts the message origin, which must equal the origin of the hosting frame.

* `up` starts the AppHosts of a workspace file one at a time, each after the previous one published its service. Started together, AppHosts that build the same projects failed on locked output files (`CS2012`). An AppHost that exits before publishing (a build error) is reported as failed at once instead of after the 90 s timeout.
* `doctor`: the gateway check validates the certificate against the real name instead of `127.0.0.1`, and the service reachability probe prefers IPv4 (a refused `::1` connect no longer eats the whole timeout on Windows).
* Samples: Identity and Consumer answer 200 on `/`.

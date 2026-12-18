# Plan: workspace file (`aspire-workspace.json`) with `up` / `down`

Status: PROPOSED. Owner agreed with the semantics in section "Decided". Items under "Open" use the stated default unless the owner says otherwise. No code written.

## Problem

Today the gateway, doctor and services view treat every live AppHost on the machine as part of one flat list. A developer who works on project A needs A plus the shared identity AppHost, but not project B. Unneeded or stopped apps show up as unhealthy/warnings although the current project does not depend on them. Starting several AppHosts is manual.

## Idea

A committed file in the repo of each project lists the AppHosts that project works with: its own and references to others (for example `../Identity/Identity.AppHost`). One command starts the set; the doctor and the services view only consider that set.

Example (default name and location, see Open):

```json
{
  "version": 1,
  "appHosts": [
    { "name": "consumer", "path": "src/Consumer.AppHost" },
    { "name": "identity", "path": "../Identity/src/Identity.AppHost", "shared": true }
  ]
}
```

## Decided (owner)

- There is ONE identity instance, as in Azure. Every project that needs it links to that single instance. Instances are not duplicated per project.
- `up` first looks at the endpoint directory: a live AppHost with that name is reused and not started again. Otherwise `up` starts it.
- `down` stops ONLY the AppHosts that this `up` started (recorded in a small state file next to the endpoint directory, with pid and start time to guard against pid reuse). Anything that was already running, or was started by another project, stays up.
- `down` shows a message when a shared AppHost it is stopping is also referenced by another project that is currently live ("identity is also used by X"). Determined from the other projects' workspace files that registered themselves through `up`.
- The doctor and the services view only evaluate AppHosts in the current project's file. Services outside the file are not warned about.

## Open (defaults used if unanswered)

1. File name and location: `aspire-workspace.json` in the repo root, discovered by walking up from the current directory (like `global.json`). `--file <path>` overrides.
2. `up` starts AppHosts for real, by running the AppHost project with `dotnet run --project <path>` as a detached process (or `aspire run` if that is what the owner uses; to confirm). It never touches certificates, trust stores, hosts file or firewall. If the gateway is not running, `up` reports it and points to `aspire-workspace start`; it does not start it silently.

## Scope

In:
- `AspireWorkspace.Core` (or Control): file model + reader with strict validation (unknown version fails, paths normalised and kept relative to the file, no path escaping surprises documented).
- `AspireWorkspace.Control`: `WorkspaceFile` discovery, `UpRunner`, `DownRunner`, started-state store, "used by" lookup, doctor filter by file.
- `AspireWorkspace.Tool`: `up`, `down` commands and `doctor`/`list`/`status` accept `--file`; JSON output stays additive.
- `AspireWorkspace.VSCode.Core` + extension: detect the file in the opened folder, "Start workspace" / "Stop workspace" buttons, services view and doctor scoped to the file, the "used by X" message on stop.
- Tests per layer, README, CHANGELOG.

Out (later): v2 topology map, publishing, auto-start on folder open.

## Add an AppHost from the extension (owner request)

The file is not edited by hand. In the extension a command "Aspire Workspace: Add AppHost..." opens the native folder picker (`showOpenDialog`, `canSelectFolders`). The sidecar (`workspace.addAppHost`) then:

1. looks in the chosen folder (and its direct children) for an AppHost project: a `.csproj` that uses `Aspire.AppHost.Sdk` or references `Aspire.Hosting.AppHost`; if there are several, the extension lets the user pick one; if none, it reports that and changes nothing;
2. derives the name from the project (editable in an input box), refuses a duplicate name;
3. writes the path relative to the workspace file (creating `aspire-workspace.json` in the opened folder when it does not exist yet, after confirmation) and marks it `shared` when it lies outside the repo.

"Remove AppHost" is the inverse, from the services view context menu. All file logic stays in .NET (Control), so the CLI can offer the same later (`aspire-workspace add <folder>`). The extension never writes the file itself.

## Security

- Starting processes from a repo file is code execution. The file only names AppHost project paths; `up` runs only `dotnet run --project` on those, never an arbitrary command string from the file. In VS Code the extension runs it only in a trusted workspace (`untrustedWorkspaces.supported=false` already) and asks for confirmation on first `up` for a given file.
- The TrustBoundary architecture test stays: no trust-store APIs in Control or the sidecar.
- Never `--yes`; `init`/`trust` keep their own prompts.

## Existing types reused

`EndpointDirectoryReader`, `ReadLiveByName`, `ProcessLiveness`, `GatewayLock`, `DoctorRunner`/`DoctorCheck`, `ListRow`, `ServiceList`, `SettingsEditor`, the sidecar NDJSON protocol. New types: `WorkspaceFile`, `WorkspaceFileReader`, `UpRunner`, `DownRunner`, `StartedStateStore`.

## Steps

- [ ] Council check: confirm none of the triggers fires (new additive file format and commands, no change to existing contracts)
- [ ] Core/Control: file model, reader, validation, tests
- [ ] Control: StartedStateStore, UpRunner, DownRunner, used-by lookup, tests with fake process starter
- [ ] Tool: `up`, `down`, `--file` on doctor/list/status
- [ ] Doctor and services filtered by the file
- [ ] Control: AppHost project detection, `AddAppHost`/`RemoveAppHost` (file edit, duplicate and path checks), tests
- [ ] Sidecar + extension: detect file, folder picker "Add AppHost...", remove, start/stop buttons, scoped views, "used by" message
- [ ] README, CHANGELOG, progress file moved to `.ai/completed/`

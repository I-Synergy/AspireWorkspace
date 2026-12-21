# Aspire Workspace for Visual Studio Code

See and control your [AspireWorkspace](https://github.com/I-Synergy/AspireWorkspace) setup from the side bar: the gateway that serves every Aspire AppHost's services at stable `https://<service>.dev.localhost` names.

## What it does

* **One Start and one Stop**: the play button in the services view starts the gateway (when it is not running) and every AppHost of the workspace file; the stop button stops the AppHosts and the gateway again. There are no separate gateway buttons.
* **Status bar**: gateway running (with its port), stopped, or unknown. Click to start everything (gateway and AppHosts) or, while something runs, to stop everything.
* **Services** (activity bar): every live service with its stable URL, direct https/http URLs and AppHost pid; open in the browser or copy. A second AppHost publishing the same name shows up as a fallback.
* **Workspace file**: **Add AppHost...** opens a folder picker, finds the AppHost project and lists it in `aspire-workspace.json` (created after a confirmation). **Up** and **Down** run `aspire-workspace up`/`down` in a terminal (the first `up` per file asks first, because it runs `dotnet run` on the listed projects). The services view and the doctor then consider only the listed AppHosts; listed ones that are not running show dimmed.
* **Workspace map** (**Open Workspace Map**, also a button in the services view): the gateway on the left, then the AppHosts, then their services, drawn like a network topology. Line width follows the requests per second of each service and turns red when it returns server errors; a dashed line is a call the service declares with `ReferenceWorkspace`; a service another one calls but that is not running shows as a dashed ghost. Click a service for its URLs, traffic and callers (**Open**, **Copy URL**), click an AppHost to fold it, drag to pan, scroll to zoom. The numbers are the last 60 seconds as counted by the gateway and refresh every 2 s while the tab is visible; without a running gateway the map still shows the structure, without traffic.
* **Doctor**: the `aspire-workspace doctor` checks as a checklist, with a button per problem (`Run init`, `Run trust`, `Start`) and the gateway port and domain with a **Change...** button.

## What it never does silently

* It never adds a certificate to a trust store, edits the hosts file or changes a firewall. `init`, `trust` and `start` run the real `aspire-workspace` command in a **visible terminal**; the tool's own prompt (certificate subject, thumbprint, scope, y/N) is what you answer. The extension never passes `--yes`.
* Changing the port or domain edits `settings.json`, which every AppHost and the gateway share, only after a confirmation that says so (and warns when an environment variable overrides it). Port and domain are deliberately not VS Code settings: `settings.json` is the single source of truth.
* Names and URLs come from a per-user directory any local process can write, so the extension treats them as untrusted: it only opens http(s) URLs on this machine, and the webviews render them as plain text. The map's webview can only ask for a refresh, or to open or copy the stable URL of a service by name; the host looks the URL up itself and opens it only if it is a local http(s) address.

## Requirements

* The `aspire-workspace` tool: `dotnet tool install --global AspireWorkspace.Tool` (the extension offers to run this after you confirm).
* The .NET runtime (10 or newer) for the extension's background process.
* Windows is the tested platform; Linux and macOS are not verified yet.

## Settings

| Setting | Default | Purpose |
| --- | --- | --- |
| `aspireWorkspace.toolPath` | `aspire-workspace` | The tool executable. |
| `aspireWorkspace.dotnetPath` | `dotnet` | The `dotnet` used for the background process. |

## Development

```powershell
cd extensions/vscode
npm install --ignore-scripts
npm run build        # bundles the extension and the webview
npm run build:core   # publishes the .NET background process into dist/core
npm test             # node:test for the TypeScript logic
npm run package      # builds the .vsix into releases/

Releases are made by `.github/workflows/vscode-release.yml` on `main`; nothing is published by hand and the version in `package.json` (`0.1.0`) is only a placeholder that the workflow replaces with `YYYY.1MMdd.1HHmm`. The icon source is `resources/icon.svg`; `resources/icon.png` is what the Marketplace shows.
```

Open the folder in VS Code and press F5 to start an Extension Development Host.

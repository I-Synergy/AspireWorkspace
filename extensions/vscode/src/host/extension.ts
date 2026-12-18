import * as vscode from "vscode";
import type { WebviewCommand } from "../common/messages.ts";
import type { SettingsSnapshot } from "../common/protocol.ts";
import { gatewayState, statusBarModel } from "../common/state.ts";
import { isSafeUrl } from "../common/urls.ts";
import { runDotnetToolInstall, runTool, runToolInTerminal, toolPath } from "./cli.ts";
import { DoctorView } from "./doctor-view.ts";
import { ServicesTree } from "./services-tree.ts";
import { Workspace } from "./workspace.ts";

export function activate(context: vscode.ExtensionContext): void {
  const workspace = new Workspace(context.extensionPath);
  const tree = new ServicesTree();
  const statusBar = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Left, 50);
  statusBar.command = "aspireWorkspace.toggleGateway";
  let settings: SettingsSnapshot | undefined;

  const doctorView = new DoctorView(
    context.extensionUri,
    (command) => void handle(command),
    () => void workspace.refreshDoctor().then(refreshSettings),
  );
  workspace.doctorWanted = () => doctorView.isVisible;

  const refreshSettings = async (): Promise<void> => {
    try {
      settings = await workspace.settings();
    } catch {
      settings = undefined;
    }
    publish();
  };

  const publish = (): void => {
    const snapshot = workspace.current;
    tree.update(snapshot);
    const model = statusBarModel(snapshot);
    statusBar.text = model.text;
    statusBar.tooltip = model.tooltip;
    statusBar.backgroundColor = model.warning ? new vscode.ThemeColor("statusBarItem.warningBackground") : undefined;
    statusBar.show();
    doctorView.update(snapshot, settings, workspace.isDoctorBusy);
    void vscode.commands.executeCommand("setContext", "aspireWorkspace.gatewayRunning", gatewayState(snapshot) === "running");
    void vscode.commands.executeCommand("setContext", "aspireWorkspace.unavailable", Boolean(snapshot.unavailable));
    void vscode.commands.executeCommand("setContext", "aspireWorkspace.noServices", snapshot.services.length === 0);
  };

  const toolMissing = async (): Promise<void> => {
    const choice = await vscode.window.showErrorMessage(`The aspire-workspace tool was not found ('${toolPath()}').`, "Install the tool\u2026");
    if (choice) {
      await installTool();
    }
  };

  const installTool = async (): Promise<void> => {
    const choice = await vscode.window.showWarningMessage(
      "Install the aspire-workspace tool?",
      { modal: true, detail: "Runs 'dotnet tool install --global AspireWorkspace.Tool' in a terminal. It installs a .NET tool for your user; nothing else is changed." },
      "Install",
    );
    if (choice === "Install" && runDotnetToolInstall() === undefined) {
      void vscode.window.showErrorMessage("The 'dotnet' command was not found. Install the .NET SDK or set aspireWorkspace.dotnetPath.");
    }
  };

  const startGateway = async (): Promise<void> => {
    if (gatewayState(workspace.current) === "running") {
      void vscode.window.showInformationMessage("The gateway is already running.");
      return;
    }
    // A visible terminal: the gateway's log is there, Ctrl+C stops it, and any prompt is the CLI's own.
    if (runToolInTerminal("Aspire Workspace Gateway", ["start"]) === undefined) {
      await toolMissing();
      return;
    }
    setTimeout(() => void workspace.refreshState(), 2500);
  };

  const stopGateway = async (): Promise<void> => {
    const gateway = workspace.current.status?.gateway;
    if (!gateway?.running) {
      void vscode.window.showInformationMessage("No gateway is running.");
      return;
    }
    const choice = await vscode.window.showWarningMessage(
      `Stop the workspace gateway (pid ${gateway.pid})?`,
      { modal: true, detail: "Services stay up but are unreachable by their stable names until the gateway runs again. This runs 'aspire-workspace stop'." },
      "Stop gateway",
    );
    if (choice !== "Stop gateway") {
      return;
    }
    try {
      const result = await runTool(["stop"]);
      workspace.output.appendLine(`aspire-workspace stop: ${result.stdout.trim() || result.stderr.trim()}`);
      if (result.code !== 0) {
        void vscode.window.showErrorMessage(`Could not stop the gateway: ${result.stderr.trim() || result.stdout.trim()}`);
      }
    } catch {
      await toolMissing();
    }
    await workspace.refreshState();
  };

  const runInTerminal = (name: string, args: readonly string[]): void => {
    if (runToolInTerminal(name, args) === undefined) {
      void toolMissing();
      return;
    }
    // No --yes, ever: init and trust show what they will do and ask in the terminal.
    setTimeout(() => void workspace.refreshAll().then(refreshSettings), 4000);
  };

  const changeSetting = async (kind: "port" | "domain"): Promise<void> => {
    let current: SettingsSnapshot;
    try {
      current = await workspace.settings();
    } catch {
      void vscode.window.showErrorMessage("The current settings could not be read.");
      return;
    }
    const overridden = kind === "port" ? current.portOverriddenByEnvironment : current.domainOverriddenByEnvironment;
    const variable = kind === "port" ? "ASPIRE_WORKSPACE_PORT" : "ASPIRE_WORKSPACE_DOMAIN";
    const value = await vscode.window.showInputBox({
      title: kind === "port" ? "Gateway port" : "Workspace domain",
      prompt: kind === "port" ? "Port the gateway listens on (443 omits the port in stable URLs)." : "Domain below which every service gets its stable name (must resolve to loopback).",
      value: kind === "port" ? String(current.port) : current.domain,
      validateInput: (text) => {
        if (kind === "port") {
          const n = Number(text);
          return Number.isInteger(n) && n >= 1 && n <= 65535 ? undefined : "Enter a port between 1 and 65535.";
        }
        return /^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?(\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)*$/i.test(text.trim().replace(/^\./, "")) ? undefined : "Use dot separated labels of letters, digits and '-'.";
      },
    });
    if (value === undefined || value.trim() === (kind === "port" ? String(current.port) : current.domain)) {
      return;
    }
    const gatewayRunning = gatewayState(workspace.current) === "running";
    const details = [
      `This writes ${current.filePath}, which every AppHost, the gateway and the tools on this machine share.`,
      overridden ? `${variable} is set in the environment and still wins over this file; change it where it is set.` : "",
      gatewayRunning ? "The running gateway keeps its old value until you restart it." : "",
      kind === "domain" ? "A new domain needs a new CA: run init afterwards, and trust again." : "",
    ].filter(Boolean).join("\n\n");
    const choice = await vscode.window.showWarningMessage(`Change the ${kind} to ${value.trim()}?`, { modal: true, detail: details }, "Write settings.json");
    if (choice !== "Write settings.json") {
      return;
    }
    try {
      await workspace.setSettings(kind === "port" ? { port: Number(value) } : { domain: value.trim() });
      await refreshSettings();
      void vscode.window.showInformationMessage(`Saved. ${gatewayRunning ? "Restart the gateway to apply it. " : ""}${kind === "domain" ? "Run init, then trust." : ""}`.trim());
    } catch (e) {
      void vscode.window.showErrorMessage(`Could not write the settings: ${e instanceof Error ? e.message : String(e)}`);
    }
  };

  const handle = async (command: WebviewCommand): Promise<void> => {
    switch (command) {
      case "refresh":
        await workspace.refreshAll();
        await refreshSettings();
        break;
      case "runInit":
        runInTerminal("Aspire Workspace: init", ["init"]);
        break;
      case "runTrust":
        runInTerminal("Aspire Workspace: trust", ["trust"]);
        break;
      case "startGateway":
        await startGateway();
        break;
      case "stopGateway":
        await stopGateway();
        break;
      case "changePort":
        await changeSetting("port");
        break;
      case "changeDomain":
        await changeSetting("domain");
        break;
    }
  };

  context.subscriptions.push(
    workspace,
    statusBar,
    vscode.window.registerTreeDataProvider("aspireWorkspace.services", tree),
    vscode.window.registerWebviewViewProvider(DoctorView.viewType, doctorView),
    workspace.onDidChange(publish),
    vscode.commands.registerCommand("aspireWorkspace.refresh", () => handle("refresh")),
    vscode.commands.registerCommand("aspireWorkspace.startGateway", () => handle("startGateway")),
    vscode.commands.registerCommand("aspireWorkspace.stopGateway", () => handle("stopGateway")),
    vscode.commands.registerCommand("aspireWorkspace.toggleGateway", () => (gatewayState(workspace.current) === "running" ? handle("stopGateway") : handle("startGateway"))),
    vscode.commands.registerCommand("aspireWorkspace.runInit", () => handle("runInit")),
    vscode.commands.registerCommand("aspireWorkspace.runTrust", () => handle("runTrust")),
    vscode.commands.registerCommand("aspireWorkspace.changePort", () => handle("changePort")),
    vscode.commands.registerCommand("aspireWorkspace.changeDomain", () => handle("changeDomain")),
    vscode.commands.registerCommand("aspireWorkspace.installTool", installTool),
    vscode.commands.registerCommand("aspireWorkspace.showOutput", () => workspace.output.show()),
    vscode.commands.registerCommand("aspireWorkspace.openUrl", (arg: unknown) => {
      const url = typeof arg === "string" ? arg : undefined;
      if (isSafeUrl(url)) {
        void vscode.env.openExternal(vscode.Uri.parse(url));
      }
    }),
    vscode.commands.registerCommand("aspireWorkspace.copyUrl", (arg: unknown) => {
      const url = typeof arg === "string" ? arg : undefined;
      if (isSafeUrl(url)) {
        void vscode.env.clipboard.writeText(url);
      }
    }),
  );

  publish();
  void workspace.refreshState().then(refreshSettings);
}

export function deactivate(): void {
  // Disposables are registered on the context; the gateway terminal is left running on purpose.
}

import * as vscode from "vscode";
import { gatewayState, type WorkspaceSnapshot } from "../common/state.ts";
import { parseWebviewMessage, type HostToWebview, type ViewState, type WebviewCommand } from "../common/messages.ts";

function nonce(): string {
  const bytes = new Uint8Array(16);
  crypto.getRandomValues(bytes);
  return Array.from(bytes, (b) => b.toString(16).padStart(2, "0")).join("");
}

/** The doctor checklist as a webview in the side bar. The webview renders data; the host decides what runs. */
export class DoctorView implements vscode.WebviewViewProvider {
  static readonly viewType = "aspireWorkspace.doctor";
  private view: vscode.WebviewView | undefined;
  private state: ViewState = { gateway: "unknown", busy: false };

  private readonly extensionUri: vscode.Uri;
  private readonly onCommand: (command: WebviewCommand) => void;
  private readonly onVisible: () => void;

  constructor(extensionUri: vscode.Uri, onCommand: (command: WebviewCommand) => void, onVisible: () => void) {
    this.extensionUri = extensionUri;
    this.onCommand = onCommand;
    this.onVisible = onVisible;
  }

  get isVisible(): boolean {
    return this.view?.visible === true;
  }

  resolveWebviewView(view: vscode.WebviewView): void {
    this.view = view;
    const dist = vscode.Uri.joinPath(this.extensionUri, "dist");
    view.webview.options = { enableScripts: true, localResourceRoots: [dist] };
    view.webview.html = this.html(view.webview, dist);
    view.webview.onDidReceiveMessage((message: unknown) => {
      const command = parseWebviewMessage(message);
      if (command) {
        this.onCommand(command);
      }
    });
    view.onDidChangeVisibility(() => {
      if (view.visible) {
        this.post();
        this.onVisible();
      }
    });
    view.onDidDispose(() => {
      this.view = undefined;
    });
    this.post();
    this.onVisible();
  }

  update(snapshot: WorkspaceSnapshot, settings: ViewState["settings"], busy: boolean): void {
    this.state = {
      gateway: gatewayState(snapshot),
      unavailable: snapshot.unavailable,
      contractError: snapshot.contractError,
      doctor: snapshot.doctor,
      settings,
      busy,
    };
    this.post();
  }

  private post(): void {
    const message: HostToWebview = { type: "state", state: this.state };
    void this.view?.webview.postMessage(message);
  }

  private html(webview: vscode.Webview, dist: vscode.Uri): string {
    const n = nonce();
    const script = webview.asWebviewUri(vscode.Uri.joinPath(dist, "webview.js"));
    const csp = `default-src 'none'; style-src 'nonce-${n}'; script-src 'nonce-${n}';`;
    return `<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="UTF-8">
<meta http-equiv="Content-Security-Policy" content="${csp}">
<meta name="viewport" content="width=device-width, initial-scale=1.0">
<style nonce="${n}">
  body { padding: 0 8px 12px; font-family: var(--vscode-font-family); font-size: var(--vscode-font-size); color: var(--vscode-foreground); }
  h3 { margin: 12px 0 6px; font-size: 11px; text-transform: uppercase; letter-spacing: .06em; color: var(--vscode-descriptionForeground); }
  .row { display: flex; gap: 6px; align-items: flex-start; padding: 3px 0; }
  .icon { width: 16px; flex: none; text-align: center; }
  .ok { color: var(--vscode-testing-iconPassed); }
  .warning { color: var(--vscode-editorWarning-foreground); }
  .failed { color: var(--vscode-testing-iconFailed); }
  .name { font-weight: 600; }
  .detail { color: var(--vscode-descriptionForeground); word-break: break-word; }
  .grow { flex: 1; min-width: 0; }
  button { background: var(--vscode-button-secondaryBackground); color: var(--vscode-button-secondaryForeground); border: 0; padding: 2px 8px; cursor: pointer; border-radius: 2px; margin-top: 2px; }
  button:hover { background: var(--vscode-button-secondaryHoverBackground); }
  button.primary { background: var(--vscode-button-background); color: var(--vscode-button-foreground); }
  button:disabled { opacity: .5; cursor: default; }
  .bar { display: flex; gap: 6px; flex-wrap: wrap; margin: 8px 0; }
  .banner { padding: 6px 8px; border-left: 3px solid var(--vscode-editorWarning-foreground); background: var(--vscode-editorWidget-background); margin: 8px 0; }
</style>
</head>
<body>
<div id="app"></div>
<script nonce="${n}" src="${script}"></script>
</body>
</html>`;
  }
}

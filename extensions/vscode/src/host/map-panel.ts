import * as vscode from "vscode";
import type { HostToMapWebview, MapViewState } from "../common/messages.ts";
import { parseMapMessage } from "../common/messages.ts";
import type { MapReport } from "../common/protocol.ts";
import { isSafeUrl } from "../common/urls.ts";
import { nonce } from "./webview-html.ts";

/** How often the open map re-reads the workspace; it stops while the tab is hidden. */
export const MAP_POLL_MS = 2000;

/** The workspace map as an editor tab. It renders data; every action it can ask for is a lookup the host resolves itself. */
export class MapPanel implements vscode.Disposable {
  static readonly viewType = "aspireWorkspace.map";
  private static current: MapPanel | undefined;

  private readonly panel: vscode.WebviewPanel;
  private readonly load: () => Promise<MapReport>;
  private timer: ReturnType<typeof setInterval> | undefined;
  private busy = false;
  private last: MapReport | undefined;
  private state: MapViewState = {};
  private disposed = false;

  /** Opens the map, or brings the open one to the front. */
  static show(extensionUri: vscode.Uri, load: () => Promise<MapReport>): void {
    if (MapPanel.current) {
      MapPanel.current.panel.reveal();
      void MapPanel.current.refresh();
      return;
    }
    MapPanel.current = new MapPanel(extensionUri, load);
    void MapPanel.current.refresh();
  }

  private constructor(extensionUri: vscode.Uri, load: () => Promise<MapReport>) {
    this.load = load;
    const dist = vscode.Uri.joinPath(extensionUri, "dist");
    this.panel = vscode.window.createWebviewPanel(MapPanel.viewType, "Aspire Workspace map", vscode.ViewColumn.Active, {
      enableScripts: true,
      localResourceRoots: [dist],
    });
    this.panel.webview.html = this.html(this.panel.webview, dist);
    this.panel.webview.onDidReceiveMessage((message: unknown) => this.onMessage(message));
    this.panel.onDidChangeViewState(() => this.schedule());
    this.panel.onDidDispose(() => this.dispose());
    this.schedule();
  }

  async refresh(): Promise<void> {
    if (this.busy || this.disposed) {
      return;
    }
    this.busy = true;
    try {
      this.last = await this.load();
      this.state = { map: this.last, updatedUtc: new Date().toISOString() };
    } catch (e) {
      // Keep the last good map and say it is stale; never invent data.
      this.state = { ...(this.last ? { map: this.last } : {}), ...(this.state.updatedUtc ? { updatedUtc: this.state.updatedUtc } : {}), error: e instanceof Error ? e.message : String(e) };
    } finally {
      this.busy = false;
    }
    this.post();
  }

  dispose(): void {
    if (this.disposed) {
      return;
    }
    this.disposed = true;
    this.stopTimer();
    if (MapPanel.current === this) {
      MapPanel.current = undefined;
    }
    this.panel.dispose();
  }

  private schedule(): void {
    this.stopTimer();
    if (this.panel.visible && !this.disposed) {
      this.timer = setInterval(() => void this.refresh(), MAP_POLL_MS);
      void this.refresh();
    }
  }

  private stopTimer(): void {
    if (this.timer) {
      clearInterval(this.timer);
      this.timer = undefined;
    }
  }

  private onMessage(message: unknown): void {
    const parsed = parseMapMessage(message);
    if (!parsed) {
      return;
    }
    if (parsed.type === "refresh") {
      void this.refresh();
      return;
    }
    const service = this.last?.services.find((s) => s.name === parsed.name && s.active);
    const url = service?.stableUrl;
    if (!isSafeUrl(url)) {
      return;
    }
    if (parsed.type === "openService") {
      void vscode.env.openExternal(vscode.Uri.parse(url));
    } else {
      void vscode.env.clipboard.writeText(url);
    }
  }

  private post(): void {
    if (this.disposed) {
      return;
    }
    const message: HostToMapWebview = { type: "map", state: this.state };
    void this.panel.webview.postMessage(message);
  }

  private html(webview: vscode.Webview, dist: vscode.Uri): string {
    const n = nonce();
    const script = webview.asWebviewUri(vscode.Uri.joinPath(dist, "map.js"));
    const csp = `default-src 'none'; style-src 'nonce-${n}'; script-src 'nonce-${n}';`;
    return `<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="UTF-8">
<meta http-equiv="Content-Security-Policy" content="${csp}">
<meta name="viewport" content="width=device-width, initial-scale=1.0">
<style nonce="${n}">
  html, body { height: 100%; margin: 0; }
  body { display: flex; flex-direction: column; font-family: var(--vscode-font-family); font-size: var(--vscode-font-size); color: var(--vscode-foreground); background: var(--vscode-editor-background); }
  #app { display: flex; flex-direction: column; height: 100%; }
  .toolbar { display: flex; gap: 8px; align-items: center; padding: 6px 10px; border-bottom: 1px solid var(--vscode-panel-border); flex: none; flex-wrap: wrap; }
  .status { color: var(--vscode-descriptionForeground); }
  .status.stale { color: var(--vscode-editorWarning-foreground); }
  .legend { margin-left: auto; color: var(--vscode-descriptionForeground); font-size: 11px; }
  button { background: var(--vscode-button-secondaryBackground); color: var(--vscode-button-secondaryForeground); border: 0; padding: 3px 10px; cursor: pointer; border-radius: 2px; }
  button:hover { background: var(--vscode-button-secondaryHoverBackground); }
  button.primary { background: var(--vscode-button-background); color: var(--vscode-button-foreground); }
  .banner { padding: 8px 10px; margin: 10px; border-left: 3px solid var(--vscode-editorWarning-foreground); background: var(--vscode-editorWidget-background); }
  .name { font-weight: 600; }
  .muted { color: var(--vscode-descriptionForeground); }
  .body { display: flex; flex: 1; min-height: 0; position: relative; }
  .canvas { flex: 1; min-width: 0; overflow: hidden; cursor: grab; }
  .canvas:active { cursor: grabbing; }
  .empty { position: absolute; left: 0; right: 0; bottom: 12px; text-align: center; color: var(--vscode-descriptionForeground); pointer-events: none; }
  .details { width: 280px; flex: none; overflow: auto; padding: 8px 12px; border-left: 1px solid var(--vscode-panel-border); background: var(--vscode-sideBar-background); }
  .details h2 { margin: 4px 0 8px; font-size: 14px; }
  .kv { display: flex; flex-direction: column; margin: 0 0 8px; }
  .kv .k { font-size: 11px; text-transform: uppercase; letter-spacing: .05em; color: var(--vscode-descriptionForeground); }
  .kv .v { word-break: break-all; }
  .buttons { display: flex; gap: 6px; margin: 0 0 10px; }
  svg { display: block; user-select: none; }
  .edge { stroke: var(--vscode-editorLineNumber-foreground); opacity: .7; }
  .edge.traffic { stroke: var(--vscode-charts-blue); opacity: 1; }
  .edge.error { stroke: var(--vscode-charts-red); opacity: 1; }
  .edge.reference { stroke: var(--vscode-charts-purple); stroke-dasharray: 5 4; opacity: .85; }
  .junction { fill: var(--vscode-editorLineNumber-foreground); }
  .junction.traffic { fill: var(--vscode-charts-blue); }
  .junction.error { fill: var(--vscode-charts-red); }
  .node .box { fill: var(--vscode-editorWidget-background); stroke: var(--vscode-panel-border); stroke-width: 1; }
  .node.interactive { cursor: pointer; }
  .node.interactive:hover .box, .node:focus .box { stroke: var(--vscode-focusBorder); }
  .node:focus { outline: none; }
  .node.selected .box { stroke: var(--vscode-focusBorder); stroke-width: 2; }
  .node .title { fill: var(--vscode-foreground); font-size: 12px; font-weight: 600; }
  .node .subtitle { fill: var(--vscode-descriptionForeground); font-size: 11px; }
  .node .dot { fill: var(--vscode-testing-iconPassed); }
  .node.stopped .dot { fill: var(--vscode-testing-iconFailed); }
  .node.fallback, .node.missing { opacity: .6; }
  .node.fallback .dot, .node.missing .dot { fill: var(--vscode-descriptionForeground); }
  .node.missing .box { stroke-dasharray: 4 3; }
  .node.appHost .dot { fill: var(--vscode-charts-blue); }
</style>
</head>
<body>
<div id="app"></div>
<script nonce="${n}" src="${script}"></script>
</body>
</html>`;
  }
}

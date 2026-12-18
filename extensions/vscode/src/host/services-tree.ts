import * as vscode from "vscode";
import { isSafeUrl } from "../common/urls.ts";
import { groupServices, type WorkspaceSnapshot } from "../common/state.ts";
import type { ServiceRow } from "../common/protocol.ts";

type Node =
  | { kind: "service"; name: string; rows: ServiceRow[] }
  | { kind: "url"; label: string; url: string }
  | { kind: "info"; label: string; description?: string }
  | { kind: "listed"; label: string; description: string };

export class ServicesTree implements vscode.TreeDataProvider<Node> {
  private readonly emitter = new vscode.EventEmitter<Node | undefined>();
  readonly onDidChangeTreeData = this.emitter.event;
  private snapshot: WorkspaceSnapshot = { services: [] };

  update(snapshot: WorkspaceSnapshot): void {
    this.snapshot = snapshot;
    this.emitter.fire(undefined);
  }

  getTreeItem(node: Node): vscode.TreeItem {
    if (node.kind === "service") {
      const active = node.rows[0];
      const item = new vscode.TreeItem(node.name, vscode.TreeItemCollapsibleState.Collapsed);
      item.description = active?.stableUrl.replace(/^https?:\/\//, "");
      item.iconPath = new vscode.ThemeIcon("circle-filled", new vscode.ThemeColor("testing.iconPassed"));
      item.contextValue = "service";
      item.tooltip = `${node.name}: ${active?.stableUrl}`;
      return item;
    }
    if (node.kind === "url") {
      const item = new vscode.TreeItem(node.label);
      item.description = node.url;
      item.contextValue = "url";
      item.iconPath = new vscode.ThemeIcon("link");
      item.command = { command: "aspireWorkspace.openUrl", title: "Open in Browser", arguments: [node.url] };
      item.resourceUri = undefined;
      return item;
    }
    if (node.kind === "listed") {
      const item = new vscode.TreeItem(node.label);
      item.description = node.description;
      item.iconPath = new vscode.ThemeIcon("circle-outline");
      item.contextValue = "listedAppHost";
      return item;
    }
    const item = new vscode.TreeItem(node.label);
    item.description = node.description;
    item.iconPath = new vscode.ThemeIcon("info");
    return item;
  }

  getChildren(node?: Node): Node[] {
    if (!node) {
      const nodes: Node[] = groupServices(this.snapshot.services).map((g) => ({ kind: "service", name: g.name, rows: g.rows }));
      if (this.snapshot.workspaceFileError) {
        nodes.push({ kind: "info", label: "aspire-workspace.json is invalid", description: this.snapshot.workspaceFileError });
      }
      // AppHosts the project lists but that are not running: shown dimmed, never as a failure.
      for (const host of this.snapshot.workspaceFile?.appHosts ?? []) {
        if (!host.running) {
          nodes.push({ kind: "listed", label: host.name, description: `not running${host.shared ? " (shared)" : ""} \u2013 run 'up'` });
        }
      }
      return nodes;
    }
    if (node.kind !== "service") {
      return [];
    }
    const children: Node[] = [];
    node.rows.forEach((row, index) => {
      const prefix = index === 0 ? "" : "Fallback: ";
      children.push(urlNode(`${prefix}Stable`, row.stableUrl));
      if (row.https) {
        children.push(urlNode(`${prefix}Direct https`, row.https));
      }
      if (row.http) {
        children.push(urlNode(`${prefix}Direct http`, row.http));
      }
      children.push({ kind: "info", label: `${prefix}AppHost pid`, description: String(row.appHostPid) });
    });
    return children;
  }
}

/** URLs come from a directory any local process can write: only local http(s) URLs become links. */
function urlNode(label: string, url: string): Node {
  return isSafeUrl(url) ? { kind: "url", label, url } : { kind: "info", label, description: "(not a local URL, ignored)" };
}

import * as vscode from "vscode";
import { parseCandidates, parseDoctor, parseMap, parseServices, parseSettings, parseStatus, parseWorkspaceFile, ContractError, type AppHostCandidate, type MapReport, type SettingsSnapshot, type WorkspaceFileInfo } from "../common/protocol.ts";
import { RpcError } from "../common/rpc-client.ts";
import type { WorkspaceSnapshot } from "../common/state.ts";
import { dotnetPath } from "./cli.ts";
import { Sidecar } from "./sidecar.ts";

/** Holds the latest answers of the background process and tells the views when they change. */
export class Workspace implements vscode.Disposable {
  private readonly emitter = new vscode.EventEmitter<WorkspaceSnapshot>();
  readonly onDidChange = this.emitter.event;
  readonly output = vscode.window.createOutputChannel("Aspire Workspace");
  private readonly sidecar: Sidecar;
  private snapshot: WorkspaceSnapshot = { services: [] };
  private doctorBusy = false;
  private changeTimer: ReturnType<typeof setTimeout> | undefined;
  doctorWanted: () => boolean = () => false;

  constructor(extensionPath: string) {
    this.sidecar = new Sidecar({
      extensionPath,
      dotnetPath: dotnetPath(),
      onEvent: (name) => {
        if (name === "changed") {
          this.scheduleRefresh();
        }
      },
      onLog: (line) => this.output.appendLine(line),
      onExit: (reason) => {
        this.output.appendLine(reason);
        this.set({ ...this.snapshot, unavailable: reason });
      },
    });
  }

  get current(): WorkspaceSnapshot {
    return this.snapshot;
  }

  get isDoctorBusy(): boolean {
    return this.doctorBusy;
  }

  /** Status and services: cheap, no network probing. */
  async refreshState(): Promise<void> {
    try {
      const folder = this.folder();
      let workspaceFile: WorkspaceFileInfo | undefined;
      let workspaceFileError: string | undefined;
      if (folder) {
        try {
          workspaceFile = parseWorkspaceFile(await this.sidecar.call("workspace.get", { folder }));
        } catch (e) {
          if (!(e instanceof RpcError && e.code === "invalid-params")) {
            throw e;
          }
          workspaceFileError = e.message;
        }
      }
      const file = workspaceFile?.filePath ?? undefined;
      const [status, services] = await Promise.all([this.sidecar.call("status"), this.sidecar.call("services", file ? { file } : undefined)]);
      this.set({ ...this.snapshot, status: parseStatus(status), services: parseServices(services), workspaceFile, workspaceFileError, unavailable: undefined, contractError: undefined });
    } catch (e) {
      this.fail(e);
    }
  }

  /** The doctor checklist: runs the real checks (DNS, ports, reachability), so only on demand. */
  async refreshDoctor(): Promise<void> {
    this.doctorBusy = true;
    this.emitter.fire(this.snapshot);
    try {
      const file = this.snapshot.workspaceFile?.filePath ?? undefined;
      const report = parseDoctor(await this.sidecar.call("doctor", file ? { file } : undefined));
      this.set({ ...this.snapshot, doctor: report, unavailable: undefined, contractError: undefined });
    } catch (e) {
      this.set({ ...this.snapshot, doctor: undefined });
      this.fail(e);
    } finally {
      this.doctorBusy = false;
      this.emitter.fire(this.snapshot);
    }
  }

  async refreshAll(): Promise<void> {
    await this.refreshState();
    await this.refreshDoctor();
  }

  /** The data of the workspace map, scoped to the workspace file when there is one. Read on demand; it is not part of the shared snapshot. */
  async map(): Promise<MapReport> {
    const file = this.snapshot.workspaceFile?.filePath ?? undefined;
    return parseMap(await this.sidecar.call("map.get", file ? { file } : undefined));
  }

  /** The folder the workspace file is looked up from: the first opened folder. */
  folder(): string | undefined {
    return vscode.workspace.workspaceFolders?.[0]?.uri.fsPath;
  }

  async candidates(folder: string): Promise<AppHostCandidate[]> {
    return parseCandidates(await this.sidecar.call("workspace.candidates", { folder }));
  }

  async addAppHost(file: string, project: string, name: string): Promise<void> {
    await this.sidecar.call("workspace.add", { file, project, name });
    await this.refreshState();
  }

  async removeAppHost(file: string, name: string): Promise<void> {
    await this.sidecar.call("workspace.remove", { file, name });
    await this.refreshState();
  }

  async settings(): Promise<SettingsSnapshot> {
    return parseSettings(await this.sidecar.call("settings.get"));
  }

  async setSettings(change: { domain?: string; port?: number }): Promise<SettingsSnapshot> {
    const result = parseSettings(await this.sidecar.call("settings.set", change));
    await this.refreshState();
    return result;
  }

  dispose(): void {
    if (this.changeTimer) {
      clearTimeout(this.changeTimer);
    }
    this.sidecar.dispose();
    this.output.dispose();
    this.emitter.dispose();
  }

  private scheduleRefresh(): void {
    if (this.changeTimer) {
      clearTimeout(this.changeTimer);
    }
    this.changeTimer = setTimeout(() => {
      void this.refreshState().then(() => (this.doctorWanted() ? this.refreshDoctor() : undefined));
    }, 300);
  }

  private fail(error: unknown): void {
    if (error instanceof ContractError) {
      this.output.appendLine(`Contract error: ${error.message}`);
      this.set({ ...this.snapshot, contractError: error.message });
    } else if (error instanceof RpcError && (error.code === "unavailable" || error.code === "closed")) {
      this.output.appendLine(error.message);
      this.set({ ...this.snapshot, unavailable: error.message });
    } else {
      const message = error instanceof Error ? error.message : String(error);
      this.output.appendLine(`Error: ${message}`);
      this.set({ ...this.snapshot, contractError: message });
    }
  }

  private set(snapshot: WorkspaceSnapshot): void {
    this.snapshot = snapshot;
    this.emitter.fire(snapshot);
  }
}

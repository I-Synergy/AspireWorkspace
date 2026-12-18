import { spawn, type ChildProcess } from "node:child_process";
import { existsSync } from "node:fs";
import * as path from "node:path";
import { RpcClient, RpcError } from "../common/rpc-client.ts";

export interface SidecarOptions {
  extensionPath: string;
  dotnetPath: string;
  onEvent: (name: string) => void;
  onLog: (line: string) => void;
  onExit: (reason: string) => void;
}

/** The .NET background process of the extension: started lazily, never at the cost of activation. */
export class Sidecar {
  private child: ChildProcess | undefined;
  private client: RpcClient | undefined;

  private readonly options: SidecarOptions;

  constructor(options: SidecarOptions) {
    this.options = options;
  }

  dllPath(): string {
    return path.join(this.options.extensionPath, "dist", "core", "AspireWorkspace.VSCode.Core.dll");
  }

  /** Starts the process if needed and waits for its ready frame. */
  async connect(): Promise<RpcClient> {
    if (this.client && !this.client.isClosed) {
      return this.client;
    }
    const dll = this.dllPath();
    if (!existsSync(dll)) {
      throw new RpcError("unavailable", `The background process is missing (${dll}). Run 'npm run build:core' in extensions/vscode.`);
    }

    const child = spawn(this.options.dotnetPath, [dll], { stdio: ["pipe", "pipe", "pipe"], windowsHide: true });
    this.child = child;
    const client = new RpcClient(child.stdin, child.stdout, { onEvent: this.options.onEvent, onStderr: this.options.onLog }, child.stderr);
    this.client = client;

    const failed = new Promise<never>((_, reject) => {
      child.once("error", (e: NodeJS.ErrnoException) => {
        const message = e.code === "ENOENT" ? `'${this.options.dotnetPath}' was not found. Install the .NET runtime (10 or newer) or set aspireWorkspace.dotnetPath.` : e.message;
        client.close(new RpcError("unavailable", message));
        reject(new RpcError("unavailable", message));
      });
    });
    child.once("exit", (code) => {
      const reason = `The background process exited (code ${code ?? "unknown"}).`;
      client.close(new RpcError("closed", reason));
      if (this.client === client) {
        this.client = undefined;
        this.child = undefined;
        this.options.onExit(reason);
      }
    });

    try {
      await Promise.race([client.ready(), failed]);
    } catch (e) {
      this.dispose();
      throw e;
    }
    return client;
  }

  async call(method: string, params?: unknown): Promise<unknown> {
    const client = await this.connect();
    return client.call(method, params);
  }

  dispose(): void {
    this.client?.close();
    this.client = undefined;
    if (this.child && !this.child.killed) {
      this.child.stdin?.end();
      this.child.kill();
    }
    this.child = undefined;
  }
}

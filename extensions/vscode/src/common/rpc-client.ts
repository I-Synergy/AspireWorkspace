import type { Readable, Writable } from "node:stream";

/** Error answered by the sidecar (stable `code`) or raised by the client itself. */
export class RpcError extends Error {
  readonly code: string;
  constructor(code: string, message: string) {
    super(message);
    this.name = "RpcError";
    this.code = code;
  }
}

interface Pending {
  resolve: (value: unknown) => void;
  reject: (error: Error) => void;
  timer: ReturnType<typeof setTimeout>;
}

export interface RpcClientOptions {
  requestTimeoutMs?: number;
  onEvent?: (name: string) => void;
  onStderr?: (line: string) => void;
}

/** A promise with its settle functions; a rejection nobody awaits is not an unhandled one. */
function deferredReady(): { promise: Promise<void>; resolve: () => void; reject: (error: Error) => void } {
  let resolve!: () => void;
  let reject!: (error: Error) => void;
  const promise = new Promise<void>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  promise.catch(() => undefined);
  return { promise, resolve, reject };
}

/**
 * NDJSON client for the sidecar: one JSON frame per line, requests matched by id, events pushed by the
 * server. Works on plain streams so it can be tested without a process.
 */
export class RpcClient {
  private nextId = 1;
  private readonly pending = new Map<number, Pending>();
  private buffer = "";
  private closed = false;
  private readonly timeoutMs: number;
  private readonly ready$ = deferredReady();

  private readonly input: Writable;
  private readonly options: RpcClientOptions;

  constructor(input: Writable, output: Readable, options: RpcClientOptions = {}, stderr?: Readable) {
    this.input = input;
    this.options = options;
    this.timeoutMs = options.requestTimeoutMs ?? 30_000;
    output.setEncoding("utf8");
    output.on("data", (chunk: string) => this.onData(chunk));
    output.on("end", () => this.close(new RpcError("closed", "The background process ended.")));
    output.on("error", (e) => this.close(new RpcError("closed", e.message)));
    if (stderr) {
      stderr.setEncoding("utf8");
      stderr.on("data", (chunk: string) => {
        for (const line of chunk.split(/\r?\n/)) {
          if (line.length > 0) {
            this.options.onStderr?.(line);
          }
        }
      });
    }
  }

  /** Resolves when the server's ready frame arrived. */
  ready(): Promise<void> {
    return this.ready$.promise;
  }

  get isClosed(): boolean {
    return this.closed;
  }

  call(method: string, params?: unknown, signal?: AbortSignal): Promise<unknown> {
    if (this.closed) {
      return Promise.reject(new RpcError("closed", "The background process is not running."));
    }
    const id = this.nextId++;
    return new Promise<unknown>((resolve, reject) => {
      const timer = setTimeout(() => {
        this.pending.delete(id);
        this.send({ id: this.nextId++, method: "cancel", params: { id } });
        reject(new RpcError("timeout", `'${method}' did not answer within ${this.timeoutMs} ms.`));
      }, this.timeoutMs);
      this.pending.set(id, { resolve, reject, timer });
      signal?.addEventListener("abort", () => {
        const entry = this.pending.get(id);
        if (entry) {
          clearTimeout(entry.timer);
          this.pending.delete(id);
          this.send({ id: this.nextId++, method: "cancel", params: { id } });
          entry.reject(new RpcError("cancelled", "The request was cancelled."));
        }
      }, { once: true });
      this.send({ id, method, params: params ?? {} });
    });
  }

  /** Fails everything outstanding; later calls reject immediately. */
  close(reason: Error = new RpcError("closed", "The client was closed.")): void {
    if (this.closed) {
      return;
    }
    this.closed = true;
    this.ready$.reject(reason);
    for (const [, entry] of this.pending) {
      clearTimeout(entry.timer);
      entry.reject(reason);
    }
    this.pending.clear();
  }

  private send(frame: unknown): void {
    try {
      this.input.write(JSON.stringify(frame) + "\n");
    } catch (e) {
      this.close(new RpcError("closed", e instanceof Error ? e.message : String(e)));
    }
  }

  private onData(chunk: string): void {
    this.buffer += chunk;
    let index: number;
    while ((index = this.buffer.indexOf("\n")) >= 0) {
      const line = this.buffer.slice(0, index).trim();
      this.buffer = this.buffer.slice(index + 1);
      if (line.length > 0) {
        this.onFrame(line);
      }
    }
  }

  private onFrame(line: string): void {
    let frame: Record<string, unknown>;
    try {
      const parsed: unknown = JSON.parse(line);
      if (typeof parsed !== "object" || parsed === null) {
        return;
      }
      frame = parsed as Record<string, unknown>;
    } catch {
      return; // not a frame (stray output); ignore
    }

    if (frame["ready"] === true) {
      this.ready$.resolve();
      return;
    }
    if (typeof frame["event"] === "string") {
      this.options.onEvent?.(frame["event"]);
      return;
    }
    const id = frame["id"];
    if (typeof id !== "number") {
      return;
    }
    const entry = this.pending.get(id);
    if (!entry) {
      return;
    }
    this.pending.delete(id);
    clearTimeout(entry.timer);
    if (frame["ok"] === true) {
      entry.resolve(frame["value"]);
    } else {
      const error = (frame["error"] ?? {}) as Record<string, unknown>;
      entry.reject(new RpcError(typeof error["code"] === "string" ? error["code"] : "internal", typeof error["message"] === "string" ? error["message"] : "Unknown error"));
    }
  }
}

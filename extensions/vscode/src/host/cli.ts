import { execFile } from "node:child_process";
import * as vscode from "vscode";
import { resolveExecutable } from "./resolve.ts";

/**
 * Every state-changing action is the real `aspire-workspace` CLI: trust, init and start run in a visible
 * terminal (the CLI's own prompt is what the user answers; the extension never passes --yes), and stop runs
 * as a short command. The terminal is started without a shell, so no argument is ever interpreted.
 */

export function toolPath(): string {
  const configured = vscode.workspace.getConfiguration("aspireWorkspace").get<string>("toolPath");
  return configured && configured.trim().length > 0 ? configured.trim() : "aspire-workspace";
}

export function dotnetPath(): string {
  const configured = vscode.workspace.getConfiguration("aspireWorkspace").get<string>("dotnetPath");
  return configured && configured.trim().length > 0 ? configured.trim() : "dotnet";
}

const terminals = new Map<string, vscode.Terminal>();

/** Opens (or re-shows) a terminal that runs the tool with fixed arguments; undefined when the tool cannot be found. */
export function runToolInTerminal(name: string, args: readonly string[]): vscode.Terminal | undefined {
  const existing = terminals.get(name);
  if (existing && existing.exitStatus === undefined) {
    existing.show();
    return existing;
  }
  const executable = resolveExecutable(toolPath());
  if (executable === undefined) {
    return undefined;
  }
  const terminal = vscode.window.createTerminal({ name, shellPath: executable, shellArgs: [...args] });
  terminals.set(name, terminal);
  terminal.show();
  return terminal;
}

/** Runs `dotnet tool install --global AspireWorkspace.Tool` in a visible terminal (after the caller confirmed). */
export function runDotnetToolInstall(): vscode.Terminal | undefined {
  const executable = resolveExecutable(dotnetPath());
  if (executable === undefined) {
    return undefined;
  }
  const terminal = vscode.window.createTerminal({ name: "Aspire Workspace: install tool", shellPath: executable, shellArgs: ["tool", "install", "--global", "AspireWorkspace.Tool"] });
  terminal.show();
  return terminal;
}

export interface ToolResult {
  code: number;
  stdout: string;
  stderr: string;
}

/** Runs the tool to completion with fixed arguments (no shell). */
export function runTool(args: readonly string[]): Promise<ToolResult> {
  return new Promise((resolve, reject) => {
    execFile(resolveExecutable(toolPath()) ?? toolPath(), [...args], { windowsHide: true, timeout: 30_000 }, (error, stdout, stderr) => {
      if (error && (error as NodeJS.ErrnoException).code === "ENOENT") {
        reject(error);
        return;
      }
      resolve({ code: exitCodeOf(error), stdout, stderr });
    });
  });
}

function exitCodeOf(error: Error | null): number {
  if (!error) {
    return 0;
  }
  const code = (error as { code?: unknown }).code;
  return typeof code === "number" ? code : 1;
}

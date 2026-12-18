import type { DoctorReport, SettingsSnapshot } from "./protocol.ts";
import type { GatewayState } from "./state.ts";

/** What the host sends to the doctor webview. All strings are untrusted data to the webview. */
export interface ViewState {
  gateway: GatewayState;
  unavailable?: string;
  contractError?: string;
  doctor?: DoctorReport;
  settings?: SettingsSnapshot;
  busy: boolean;
}

export type HostToWebview = { type: "state"; state: ViewState };

/**
 * The only messages the webview may send: a closed set with no arguments. Nothing a webview sends can
 * name a program, a path or a flag; each type maps to one fixed host action.
 */
export const WEBVIEW_COMMANDS = ["refresh", "runInit", "runTrust", "runUp", "startGateway", "stopGateway", "changePort", "changeDomain"] as const;
export type WebviewCommand = (typeof WEBVIEW_COMMANDS)[number];
export type WebviewToHost = { type: WebviewCommand };

export function parseWebviewMessage(value: unknown): WebviewCommand | undefined {
  if (typeof value !== "object" || value === null) {
    return undefined;
  }
  const type = (value as Record<string, unknown>)["type"];
  return typeof type === "string" && (WEBVIEW_COMMANDS as readonly string[]).includes(type) ? (type as WebviewCommand) : undefined;
}

/** The doctor's `fix` hint maps to exactly one webview command. */
export function commandForFix(fix: "init" | "trust" | "start" | "up"): WebviewCommand {
  const commands: Record<typeof fix, WebviewCommand> = { init: "runInit", trust: "runTrust", up: "runUp", start: "startGateway" };
  return commands[fix];
}

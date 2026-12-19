import type { DoctorReport, MapReport, SettingsSnapshot } from "./protocol.ts";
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

/** What the host sends to the workspace map webview. */
export interface MapViewState {
  map?: MapReport;
  /** Why the latest refresh failed; with a map present the map is shown as stale. */
  error?: string;
  /** When the shown map was read (ISO, host clock). */
  updatedUtc?: string;
}

export type HostToMapWebview = { type: "map"; state: MapViewState };

/**
 * What the map webview may send. `openService` and `copyUrl` carry a service name that is only a lookup key: the host resolves it
 * against its own latest data and opens or copies the stable URL it finds there (and only if it is a local http(s) URL).
 */
export type MapMessage = { type: "refresh" } | { type: "openService"; name: string } | { type: "copyUrl"; name: string };

const SERVICE_NAME = /^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$/;

export function parseMapMessage(value: unknown): MapMessage | undefined {
  if (typeof value !== "object" || value === null) {
    return undefined;
  }
  const o = value as Record<string, unknown>;
  if (o["type"] === "refresh") {
    return { type: "refresh" };
  }
  if ((o["type"] === "openService" || o["type"] === "copyUrl") && typeof o["name"] === "string" && SERVICE_NAME.test(o["name"])) {
    return { type: o["type"], name: o["name"] };
  }
  return undefined;
}

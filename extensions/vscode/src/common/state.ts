import type { DoctorReport, ServiceRow, StatusReport, WorkspaceFileInfo } from "./protocol.ts";

/** What the status bar and the views show. "unknown" is the fail-closed state: never shown as healthy. */
export type GatewayState = "running" | "stopped" | "unknown" | "unavailable";

export interface WorkspaceSnapshot {
  status?: StatusReport;
  services: ServiceRow[];
  doctor?: DoctorReport;
  /** The workspace file above the opened folder; services and doctor are scoped to it when present. */
  workspaceFile?: WorkspaceFileInfo;
  /** Set when the workspace file exists but is invalid; everything stays unscoped until it is fixed. */
  workspaceFileError?: string;
  /** Set when the sidecar or its contract is not usable. */
  unavailable?: string;
  /** Set when the last status/doctor answer was rejected by the contract check. */
  contractError?: string;
}

export function gatewayState(snapshot: WorkspaceSnapshot): GatewayState {
  if (snapshot.unavailable) {
    return "unavailable";
  }
  if (snapshot.contractError || !snapshot.status) {
    return "unknown";
  }
  return snapshot.status.gateway.running ? "running" : "stopped";
}

/**
 * What the single Start and Stop buttons depend on. Start is offered while anything that belongs to the workspace is not running yet;
 * Stop is offered while anything runs. Both can show at once while only part of the workspace runs.
 */
export interface RunState {
  /** The gateway or at least one service runs. */
  anyRunning: boolean;
  /** The gateway runs and every AppHost listed in the workspace file has published its service. */
  allRunning: boolean;
}

export function runState(snapshot: WorkspaceSnapshot): RunState {
  const gatewayRunning = gatewayState(snapshot) === "running";
  const listed = snapshot.workspaceFile?.appHosts ?? [];
  return {
    anyRunning: gatewayRunning || snapshot.services.length > 0 || listed.some((a) => a.running),
    allRunning: gatewayRunning && listed.every((a) => a.running),
  };
}

export interface StatusBarModel {
  text: string;
  tooltip: string;
  warning: boolean;
}

export function statusBarModel(snapshot: WorkspaceSnapshot): StatusBarModel {
  const state = gatewayState(snapshot);
  const status = snapshot.status;
  switch (state) {
    case "unavailable":
      return { text: "$(warning) Aspire: unavailable", tooltip: snapshot.unavailable ?? "The background process is not available.", warning: true };
    case "unknown":
      return { text: "$(question) Aspire: unknown", tooltip: snapshot.contractError ?? "State not known yet.", warning: true };
    case "running": {
      const port = status?.gateway.port ?? status?.port;
      const failing = snapshot.doctor && !snapshot.doctor.ok;
      return {
        text: `$(server) Aspire: :${port}${failing ? " $(warning)" : ""}`,
        tooltip: `Gateway running (pid ${status?.gateway.pid}) for *.${status?.domain}${failing ? ". Doctor reports problems." : ""}\nClick to stop everything.`,
        warning: Boolean(failing),
      };
    }
    default:
      return { text: "$(circle-slash) Aspire: stopped", tooltip: `Gateway not running for *.${status?.domain}. Click to start everything.`, warning: false };
  }
}

/** Groups rows by service name, active row first; names ordered. */
export function groupServices(rows: ServiceRow[]): { name: string; rows: ServiceRow[] }[] {
  const byName = new Map<string, ServiceRow[]>();
  for (const row of rows) {
    const list = byName.get(row.name) ?? [];
    list.push(row);
    byName.set(row.name, list);
  }
  return [...byName.entries()]
    .sort(([a], [b]) => compareOrdinal(a, b))
    .map(([name, list]) => ({ name, rows: [...list].sort((a, b) => Number(b.active) - Number(a.active)) }));
}

function compareOrdinal(a: string, b: string): number {
  if (a < b) {
    return -1;
  }
  return a > b ? 1 : 0;
}

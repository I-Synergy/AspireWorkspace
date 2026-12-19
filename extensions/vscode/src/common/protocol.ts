/**
 * Typed, fail-closed views of the sidecar's JSON. Anything that does not match the documented
 * contract (wrong shape, unknown schemaVersion) throws a ContractError; callers show "unknown",
 * never "healthy".
 */

export const SUPPORTED_SCHEMA_VERSION = 1;

export class ContractError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "ContractError";
  }
}

export type CheckStatus = "ok" | "warning" | "failed";
export type FixCommand = "init" | "trust" | "start" | "up";

export interface GatewayInfo {
  running: boolean;
  pid: number | null;
  port: number | null;
  startUtc: string | null;
}

export interface StatusReport {
  schemaVersion: number;
  domain: string;
  port: number;
  crlPort: number;
  directory: string;
  gateway: GatewayInfo;
  ca: { exists: boolean; notAfter: string | null; trusted: boolean | null };
}

export interface DoctorCheck {
  id: string;
  name: string;
  status: CheckStatus;
  detail: string;
  fix: FixCommand | null;
}

export interface DoctorReport {
  schemaVersion: number;
  ok: boolean;
  checks: DoctorCheck[];
}

export interface ServiceRow {
  name: string;
  https: string | null;
  http: string | null;
  stableUrl: string;
  appHostPid: number;
  updatedUtc: string;
  active: boolean;
}

export interface WorkspaceAppHostInfo {
  name: string;
  path: string;
  shared: boolean;
  running: boolean;
}

/** The aspire-workspace.json above the opened folder, or filePath null when there is none. */
export interface WorkspaceFileInfo {
  filePath: string | null;
  appHosts: WorkspaceAppHostInfo[];
}

export interface AppHostCandidate {
  project: string;
  suggestedName: string;
}

export interface MapTraffic {
  requests: number;
  errors: number;
  perSecond: number;
  errorRate: number;
}

export interface MapService {
  name: string;
  appHostPid: number;
  https: string | null;
  http: string | null;
  stableUrl: string;
  /** The entry the gateway routes to; older entries of the same name are fallbacks. */
  active: boolean;
  /** Names this service declares it calls. They may not be running. */
  references: string[];
  /** Gateway counters; only ever present on the active entry, and only when the gateway answered. */
  traffic: MapTraffic | null;
}

export interface MapAppHost {
  pid: number;
  startUtc: string;
  services: string[];
}

export interface MapReport {
  schemaVersion: number;
  gateway: { running: boolean; pid: number | null; port: number | null; domain: string };
  appHosts: MapAppHost[];
  services: MapService[];
  trafficAvailable: boolean;
  windowSeconds: number | null;
}

export interface SettingsSnapshot {
  domain: string;
  port: number;
  crlPort: number;
  fileDomain: string | null;
  filePort: number | null;
  domainOverriddenByEnvironment: boolean;
  portOverriddenByEnvironment: boolean;
  filePath: string;
}

type Obj = Record<string, unknown>;

function obj(value: unknown, what: string): Obj {
  if (typeof value !== "object" || value === null || Array.isArray(value)) {
    throw new ContractError(`${what} is not an object`);
  }
  return value as Obj;
}

function str(o: Obj, key: string): string {
  const v = o[key];
  if (typeof v !== "string") {
    throw new ContractError(`'${key}' is not a string`);
  }
  return v;
}

function strOrNull(o: Obj, key: string): string | null {
  const v = o[key];
  if (v === null || v === undefined) {
    return null;
  }
  if (typeof v !== "string") {
    throw new ContractError(`'${key}' is not a string or null`);
  }
  return v;
}

function num(o: Obj, key: string): number {
  const v = o[key];
  if (typeof v !== "number" || !Number.isFinite(v)) {
    throw new ContractError(`'${key}' is not a number`);
  }
  return v;
}

function numOrNull(o: Obj, key: string): number | null {
  const v = o[key];
  if (v === null || v === undefined) {
    return null;
  }
  if (typeof v !== "number" || !Number.isFinite(v)) {
    throw new ContractError(`'${key}' is not a number or null`);
  }
  return v;
}

function bool(o: Obj, key: string): boolean {
  const v = o[key];
  if (typeof v !== "boolean") {
    throw new ContractError(`'${key}' is not a boolean`);
  }
  return v;
}

function boolOrNull(o: Obj, key: string): boolean | null {
  const v = o[key];
  if (v === null || v === undefined) {
    return null;
  }
  if (typeof v !== "boolean") {
    throw new ContractError(`'${key}' is not a boolean or null`);
  }
  return v;
}

function schema(o: Obj): number {
  const version = num(o, "schemaVersion");
  if (version !== SUPPORTED_SCHEMA_VERSION) {
    throw new ContractError(`unsupported schemaVersion ${version} (this extension understands ${SUPPORTED_SCHEMA_VERSION}); update the aspire-workspace tool or the extension`);
  }
  return version;
}

export function parseStatus(value: unknown): StatusReport {
  const o = obj(value, "status");
  const gateway = obj(o["gateway"], "gateway");
  const ca = obj(o["ca"], "ca");
  return {
    schemaVersion: schema(o),
    domain: str(o, "domain"),
    port: num(o, "port"),
    crlPort: num(o, "crlPort"),
    directory: str(o, "directory"),
    gateway: { running: bool(gateway, "running"), pid: numOrNull(gateway, "pid"), port: numOrNull(gateway, "port"), startUtc: strOrNull(gateway, "startUtc") },
    ca: { exists: bool(ca, "exists"), notAfter: strOrNull(ca, "notAfter"), trusted: boolOrNull(ca, "trusted") },
  };
}

export function parseDoctor(value: unknown): DoctorReport {
  const o = obj(value, "doctor report");
  const checks = o["checks"];
  if (!Array.isArray(checks)) {
    throw new ContractError("'checks' is not an array");
  }
  return {
    schemaVersion: schema(o),
    ok: bool(o, "ok"),
    checks: checks.map((raw) => {
      const c = obj(raw, "check");
      const status = str(c, "status");
      if (status !== "ok" && status !== "warning" && status !== "failed") {
        throw new ContractError(`unknown check status '${status}'`);
      }
      const fix = strOrNull(c, "fix");
      // An unknown fix is dropped rather than trusted: the UI only ever offers commands it knows.
      const knownFix = fix === "init" || fix === "trust" || fix === "start" || fix === "up" ? fix : null;
      return { id: str(c, "id"), name: str(c, "name"), status, detail: str(c, "detail"), fix: knownFix };
    }),
  };
}

export function parseServices(value: unknown): ServiceRow[] {
  if (!Array.isArray(value)) {
    throw new ContractError("services is not an array");
  }
  return value.map((raw) => {
    const r = obj(raw, "service");
    return {
      name: str(r, "name"),
      https: strOrNull(r, "https"),
      http: strOrNull(r, "http"),
      stableUrl: str(r, "stableUrl"),
      appHostPid: num(r, "appHostPid"),
      updatedUtc: str(r, "updatedUtc"),
      active: bool(r, "active"),
    };
  });
}

export function parseSettings(value: unknown): SettingsSnapshot {
  const o = obj(value, "settings");
  return {
    domain: str(o, "domain"),
    port: num(o, "port"),
    crlPort: num(o, "crlPort"),
    fileDomain: strOrNull(o, "fileDomain"),
    filePort: numOrNull(o, "filePort"),
    domainOverriddenByEnvironment: bool(o, "domainOverriddenByEnvironment"),
    portOverriddenByEnvironment: bool(o, "portOverriddenByEnvironment"),
    filePath: str(o, "filePath"),
  };
}

export function parseWorkspaceFile(value: unknown): WorkspaceFileInfo {
  const o = obj(value, "workspace file");
  const hosts = o["appHosts"];
  if (!Array.isArray(hosts)) {
    throw new ContractError("'appHosts' is not an array");
  }
  return {
    filePath: strOrNull(o, "filePath"),
    appHosts: hosts.map((raw) => {
      const h = obj(raw, "appHost");
      return { name: str(h, "name"), path: str(h, "path"), shared: bool(h, "shared"), running: bool(h, "running") };
    }),
  };
}

export function parseCandidates(value: unknown): AppHostCandidate[] {
  if (!Array.isArray(value)) {
    throw new ContractError("candidates is not an array");
  }
  return value.map((raw) => {
    const c = obj(raw, "candidate");
    return { project: str(c, "project"), suggestedName: str(c, "suggestedName") };
  });
}

function arr(o: Obj, key: string): unknown[] {
  const v = o[key];
  if (!Array.isArray(v)) {
    throw new ContractError(`'${key}' is not an array`);
  }
  return v;
}

function strings(o: Obj, key: string): string[] {
  return arr(o, key).map((v) => {
    if (typeof v !== "string") {
      throw new ContractError(`'${key}' holds a value that is not a string`);
    }
    return v;
  });
}

function nonNegative(o: Obj, key: string): number {
  const v = num(o, key);
  if (v < 0) {
    throw new ContractError(`'${key}' is negative`);
  }
  return v;
}

function parseTraffic(raw: unknown): MapTraffic | null {
  if (raw === null || raw === undefined) {
    return null;
  }
  const t = obj(raw, "traffic");
  const traffic = { requests: nonNegative(t, "requests"), errors: nonNegative(t, "errors"), perSecond: nonNegative(t, "perSecond"), errorRate: nonNegative(t, "errorRate") };
  if (traffic.errors > traffic.requests || traffic.errorRate > 1) {
    throw new ContractError("traffic numbers are inconsistent");
  }
  return traffic;
}

/** The workspace map. Any deviation (unknown schemaVersion, wrong type, inconsistent numbers) throws; the map shows "unknown", never invented data. */
export function parseMap(value: unknown): MapReport {
  const o = obj(value, "map");
  const gateway = obj(o["gateway"], "gateway");
  return {
    schemaVersion: schema(o),
    gateway: { running: bool(gateway, "running"), pid: numOrNull(gateway, "pid"), port: numOrNull(gateway, "port"), domain: str(gateway, "domain") },
    appHosts: arr(o, "appHosts").map((raw) => {
      const a = obj(raw, "appHost");
      return { pid: num(a, "pid"), startUtc: str(a, "startUtc"), services: strings(a, "services") };
    }),
    services: arr(o, "services").map((raw) => {
      const r = obj(raw, "service");
      return {
        name: str(r, "name"),
        appHostPid: num(r, "appHostPid"),
        https: strOrNull(r, "https"),
        http: strOrNull(r, "http"),
        stableUrl: str(r, "stableUrl"),
        active: bool(r, "active"),
        references: strings(r, "references"),
        traffic: parseTraffic(r["traffic"]),
      };
    }),
    trafficAvailable: bool(o, "trafficAvailable"),
    windowSeconds: numOrNull(o, "windowSeconds"),
  };
}

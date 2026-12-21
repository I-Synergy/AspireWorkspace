import assert from "node:assert/strict";
import { test } from "node:test";
import type { ServiceRow, StatusReport } from "../src/common/protocol.ts";
import { gatewayState, groupServices, runState, statusBarModel } from "../src/common/state.ts";

const status = (running: boolean): StatusReport => ({
  schemaVersion: 1,
  domain: "dev.localhost",
  port: 443,
  crlPort: 18443,
  directory: "d",
  gateway: { running, pid: running ? 4711 : null, port: running ? 443 : null, startUtc: null },
  ca: { exists: true, notAfter: null, trusted: true },
});

const row = (name: string, pid: number, active: boolean): ServiceRow => ({ name, https: null, http: null, stableUrl: `https://${name}.dev.localhost`, appHostPid: pid, updatedUtc: "", active });

test("gateway state: running, stopped, and fail-closed unknown/unavailable", () => {
  assert.equal(gatewayState({ services: [], status: status(true) }), "running");
  assert.equal(gatewayState({ services: [], status: status(false) }), "stopped");
  assert.equal(gatewayState({ services: [] }), "unknown");
  assert.equal(gatewayState({ services: [], status: status(true), contractError: "bad" }), "unknown", "a rejected answer is never shown as running");
  assert.equal(gatewayState({ services: [], status: status(true), unavailable: "no dotnet" }), "unavailable");
});

test("status bar text per state", () => {
  assert.match(statusBarModel({ services: [], status: status(true) }).text, /Aspire: :443/);
  assert.match(statusBarModel({ services: [], status: status(false) }).text, /stopped/);
  assert.match(statusBarModel({ services: [] }).text, /unknown/);
  assert.equal(statusBarModel({ services: [] }).warning, true);
  const failing = statusBarModel({ services: [], status: status(true), doctor: { schemaVersion: 1, ok: false, checks: [] } });
  assert.equal(failing.warning, true);
  assert.match(failing.tooltip, /Doctor reports problems/);
});

test("services are grouped by name, names ordered, active row first", () => {
  const groups = groupServices([row("orders", 2, false), row("identity", 1, true), row("orders", 3, true)]);
  assert.deepEqual(groups.map((g) => g.name), ["identity", "orders"]);
  assert.deepEqual(groups[1]?.rows.map((r) => r.appHostPid), [3, 2]);
});

const file = (running: string[], ...names: string[]) => ({ filePath: "/repo/aspire-workspace.json", appHosts: names.map((name) => ({ name, path: name + "/", shared: false, running: running.includes(name) })) });

test("run state: Start while something is missing, Stop while something runs", () => {
  const nothing = runState({ services: [], status: status(false), workspaceFile: file([], "identity") });
  assert.deepEqual(nothing, { anyRunning: false, allRunning: false });

  const partial = runState({ services: [row("identity", 1, true)], status: status(true), workspaceFile: file(["identity"], "identity", "consumer") });
  assert.deepEqual(partial, { anyRunning: true, allRunning: false }, "both buttons show while part of the workspace runs");

  const all = runState({ services: [row("identity", 1, true), row("consumer", 2, true)], status: status(true), workspaceFile: file(["identity", "consumer"], "identity", "consumer") });
  assert.deepEqual(all, { anyRunning: true, allRunning: true });

  assert.deepEqual(runState({ services: [row("identity", 1, true)], status: status(false), workspaceFile: file(["identity"], "identity") }), { anyRunning: true, allRunning: false }, "services without a gateway: start brings the gateway up");
  assert.deepEqual(runState({ services: [], status: status(true) }), { anyRunning: true, allRunning: true }, "no workspace file: the gateway alone is everything");
  assert.deepEqual(runState({ services: [] }), { anyRunning: false, allRunning: false }, "unknown state is never shown as running");
});

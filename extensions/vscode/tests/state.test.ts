import assert from "node:assert/strict";
import { test } from "node:test";
import type { ServiceRow, StatusReport } from "../src/common/protocol.ts";
import { gatewayState, groupServices, statusBarModel } from "../src/common/state.ts";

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

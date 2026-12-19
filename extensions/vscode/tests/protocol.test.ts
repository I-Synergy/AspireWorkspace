import assert from "node:assert/strict";
import { test } from "node:test";
import { ContractError, parseDoctor, parseServices, parseSettings, parseStatus, parseCandidates, parseMap, parseWorkspaceFile } from "../src/common/protocol.ts";

const status = {
  schemaVersion: 1,
  domain: "dev.localhost",
  port: 443,
  crlPort: 18443,
  directory: "C:\\data\\endpoints",
  gateway: { running: true, pid: 4711, port: 443, startUtc: "2026-12-18T10:00:00Z" },
  ca: { exists: true, notAfter: "2031-12-18T10:00:00+00:00", trusted: false },
};

test("parseStatus accepts the documented shape (the golden JSON of the sidecar)", () => {
  const parsed = parseStatus(status);
  assert.equal(parsed.gateway.running, true);
  assert.equal(parsed.ca.trusted, false);
});

test("parseStatus accepts nulls where the contract allows them", () => {
  const parsed = parseStatus({ ...status, gateway: { running: false, pid: null, port: null, startUtc: null }, ca: { exists: false, notAfter: null, trusted: null } });
  assert.equal(parsed.gateway.pid, null);
  assert.equal(parsed.ca.trusted, null);
});

test("an unknown schemaVersion fails closed", () => {
  assert.throws(() => parseStatus({ ...status, schemaVersion: 2 }), ContractError);
  assert.throws(() => parseDoctor({ schemaVersion: 99, ok: true, checks: [] }), /unsupported schemaVersion/);
});

test("a wrong shape fails closed instead of defaulting to healthy", () => {
  assert.throws(() => parseStatus({ ...status, gateway: { running: "yes" } }), ContractError);
  assert.throws(() => parseStatus(null), ContractError);
  assert.throws(() => parseDoctor({ schemaVersion: 1, ok: true }), ContractError);
  assert.throws(() => parseDoctor({ schemaVersion: 1, ok: true, checks: [{ id: "a", name: "A", status: "great", detail: "", fix: null }] }), /unknown check status/);
});

test("parseDoctor keeps known fixes and drops unknown ones", () => {
  const report = parseDoctor({
    schemaVersion: 1,
    ok: false,
    checks: [
      { id: "certificates", name: "Certificates", status: "failed", detail: "missing", fix: "init" },
      { id: "x", name: "X", status: "warning", detail: "d", fix: "rm -rf /" },
      { id: "settings", name: "Settings", status: "ok", detail: "d", fix: null },
    ],
  });
  assert.deepEqual(report.checks.map((c) => c.fix), ["init", null, null]);
});

test("parseServices and parseSettings validate their rows", () => {
  const rows = parseServices([{ name: "identity", https: "https://localhost:1", http: null, stableUrl: "https://identity.dev.localhost", appHostPid: 5, updatedUtc: "2026-12-18T10:00:00Z", active: true }]);
  assert.equal(rows[0]?.name, "identity");
  assert.throws(() => parseServices({}), ContractError);
  assert.throws(() => parseServices([{ name: 1 }]), ContractError);
  const settings = parseSettings({ domain: "d", port: 1, crlPort: 2, fileDomain: null, filePort: null, domainOverriddenByEnvironment: false, portOverriddenByEnvironment: true, filePath: "p" });
  assert.equal(settings.portOverriddenByEnvironment, true);
});

test("parseWorkspaceFile accepts no file and a list, and rejects the wrong shape", () => {
  assert.deepEqual(parseWorkspaceFile({ filePath: null, appHosts: [] }), { filePath: null, appHosts: [] });
  const info = parseWorkspaceFile({ filePath: "C:/r/aspire-workspace.json", appHosts: [{ name: "identity", path: "../i", shared: true, running: false }] });
  assert.equal(info.appHosts[0]?.shared, true);
  assert.throws(() => parseWorkspaceFile({ filePath: null, appHosts: "x" }), /not an array/);
  assert.throws(() => parseWorkspaceFile({ filePath: null, appHosts: [{ name: "a", path: "b", shared: "yes", running: false }] }), /not a boolean/);
});

test("parseCandidates and the 'up' fix", () => {
  assert.deepEqual(parseCandidates([{ project: "C:/a.csproj", suggestedName: "a" }]), [{ project: "C:/a.csproj", suggestedName: "a" }]);
  assert.throws(() => parseCandidates({}), /not an array/);
  const report = parseDoctor({ schemaVersion: 1, ok: true, checks: [{ id: "service:x", name: "Service x", status: "warning", detail: "d", fix: "up" }] });
  assert.equal(report.checks[0]?.fix, "up");
});

const map = {
  schemaVersion: 1,
  gateway: { running: true, pid: 4711, port: 443, domain: "dev.localhost" },
  appHosts: [{ pid: 5, startUtc: "2026-12-18T10:00:00Z", services: ["consumer"] }],
  services: [
    {
      name: "consumer",
      appHostPid: 5,
      https: "https://localhost:61027",
      http: null,
      stableUrl: "https://consumer.dev.localhost",
      active: true,
      references: ["identity"],
      traffic: { requests: 10, errors: 1, perSecond: 0.167, errorRate: 0.1 },
    },
  ],
  trafficAvailable: true,
  windowSeconds: 60,
};

test("parseMap accepts the documented shape (the golden JSON of the sidecar)", () => {
  const parsed = parseMap(map);
  assert.equal(parsed.services[0]?.references[0], "identity");
  assert.equal(parsed.services[0]?.traffic?.requests, 10);
  assert.equal(parsed.gateway.port, 443);
});

test("parseMap accepts no traffic and a stopped gateway", () => {
  const parsed = parseMap({ ...map, gateway: { running: false, pid: null, port: null, domain: "dev.localhost" }, trafficAvailable: false, windowSeconds: null, services: [{ ...map.services[0], traffic: null }] });
  assert.equal(parsed.trafficAvailable, false);
  assert.equal(parsed.services[0]?.traffic, null);
});

test("parseMap fails closed on anything that is not the contract", () => {
  assert.throws(() => parseMap({ ...map, schemaVersion: 2 }), /unsupported schemaVersion/);
  assert.throws(() => parseMap(null), ContractError);
  assert.throws(() => parseMap({ ...map, services: {} }), /not an array/);
  assert.throws(() => parseMap({ ...map, trafficAvailable: "yes" }), /not a boolean/);
  assert.throws(() => parseMap({ ...map, services: [{ ...map.services[0], references: ["a", 1] }] }), /not a string/);
  assert.throws(() => parseMap({ ...map, services: [{ ...map.services[0], traffic: { requests: -1, errors: 0, perSecond: 0, errorRate: 0 } }] }), /negative/);
  assert.throws(() => parseMap({ ...map, services: [{ ...map.services[0], traffic: { requests: 1, errors: 5, perSecond: 0, errorRate: 0 } }] }), /inconsistent/);
  assert.throws(() => parseMap({ ...map, services: [{ ...map.services[0], traffic: { requests: 1, errors: 0, perSecond: 0, errorRate: 3 } }] }), /inconsistent/);
  assert.throws(() => parseMap({ ...map, appHosts: [{ pid: "5", startUtc: "x", services: [] }] }), /not a number/);
});

import assert from "node:assert/strict";
import { test } from "node:test";
import { edgeWidth, formatPercent, formatRate, layoutMap, SIZE } from "../src/common/map-layout.ts";
import type { MapReport, MapService } from "../src/common/protocol.ts";

function service(name: string, appHostPid: number, extra: Partial<MapService> = {}): MapService {
  return { name, appHostPid, https: `https://localhost:1`, http: null, stableUrl: `https://${name}.dev.localhost`, active: true, references: [], traffic: null, ...extra };
}

function report(services: MapService[], extra: Partial<MapReport> = {}): MapReport {
  const pids = [...new Set(services.map((s) => s.appHostPid))].sort((a, b) => a - b);
  return {
    schemaVersion: 1,
    gateway: { running: true, pid: 1, port: 443, domain: "dev.localhost" },
    appHosts: pids.map((pid) => ({ pid, startUtc: "2026-12-18T10:00:00Z", services: services.filter((s) => s.appHostPid === pid).map((s) => s.name) })),
    services,
    trafficAvailable: false,
    windowSeconds: null,
    ...extra,
  };
}

const traffic = (perSecond: number, errors = 0) => ({ requests: Math.max(1, Math.round(perSecond * 60)), errors, perSecond, errorRate: errors === 0 ? 0 : 0.2 });

test("an empty workspace is a lone gateway node", () => {
  const layout = layoutMap(report([], { gateway: { running: false, pid: null, port: null, domain: "dev.localhost" } }));
  assert.equal(layout.nodes.length, 1);
  assert.equal(layout.nodes[0]?.kind, "gateway");
  assert.equal(layout.nodes[0]?.status, "stopped");
  assert.equal(layout.nodes[0]?.subtitle, "not running");
  assert.equal(layout.edges.length, 0);
  assert.ok(layout.width > 0 && layout.height > 0);
});

test("columns run gateway, AppHosts, services; no two nodes overlap", () => {
  const layout = layoutMap(report([service("a", 10), service("b", 10), service("c", 20), service("d", 30), service("e", 30)]));
  const gateway = layout.nodes.find((n) => n.kind === "gateway")!;
  const hosts = layout.nodes.filter((n) => n.kind === "appHost");
  const services = layout.nodes.filter((n) => n.kind === "service");
  assert.equal(hosts.length, 3);
  assert.equal(services.length, 5);
  assert.ok(hosts.every((h) => h.x > gateway.x + gateway.width));
  assert.ok(services.every((s) => hosts.every((h) => s.x > h.x + h.width)));
  for (const a of layout.nodes) {
    for (const b of layout.nodes) {
      if (a !== b && a.x === b.x) {
        assert.ok(a.y + a.height <= b.y || b.y + b.height <= a.y, `${a.id} overlaps ${b.id}`);
      }
    }
  }
  assert.ok(layout.nodes.every((n) => n.x + n.width <= layout.width && n.y + n.height <= layout.height));
});

test("an AppHost is centred on its services and the gateway on the AppHosts", () => {
  const layout = layoutMap(report([service("a", 10), service("b", 10), service("c", 10)]));
  const host = layout.nodes.find((n) => n.kind === "appHost")!;
  const services = layout.nodes.filter((n) => n.kind === "service");
  const middle = (services[0]!.y + services[2]!.y + services[2]!.height) / 2;
  assert.equal(host.y + host.height / 2, middle);
  const gateway = layout.nodes.find((n) => n.kind === "gateway")!;
  assert.equal(gateway.y + gateway.height / 2, host.y + host.height / 2);
});

test("tree edges are orthogonal and junction dots mark splits only", () => {
  const layout = layoutMap(report([service("a", 10), service("b", 10), service("c", 20)]));
  for (const edge of layout.edges) {
    for (let i = 1; i < edge.points.length; i++) {
      const [px, py] = edge.points[i - 1]!;
      const [qx, qy] = edge.points[i]!;
      assert.ok(px === qx || py === qy, `${edge.id} has a diagonal segment`);
    }
  }
  const toHosts = layout.edges.filter((e) => e.from === "gateway");
  assert.equal(toHosts.length, 2);
  assert.ok(toHosts.every((e) => e.junction));
  const fromSingle = layout.edges.find((e) => e.from === "host:20");
  assert.equal(fromSingle?.junction, undefined, "a host with one service does not split");
});

test("edge width and tone follow the traffic below the edge, and errors turn it red", () => {
  const layout = layoutMap(report([service("a", 10, { traffic: traffic(50) }), service("b", 10, { traffic: traffic(2, 3) }), service("quiet", 20, { traffic: traffic(0) })], { trafficAvailable: true, windowSeconds: 60 }));
  const edge = (to: string) => layout.edges.find((e) => e.to === to)!;
  assert.equal(edge("svc:10:a").tone, "traffic");
  assert.equal(edge("svc:10:b").tone, "error");
  assert.equal(edge("svc:20:quiet").tone, "idle");
  assert.ok(edge("svc:10:a").width > edge("svc:20:quiet").width);
  assert.equal(edge("host:10").tone, "error", "an AppHost edge carries the errors of its services");
  assert.equal(edge("host:10").width, edgeWidth(52));
});

test("a fallback entry is dimmed, carries no traffic and is never the target of a reference", () => {
  const layout = layoutMap(report([service("identity", 10, { traffic: traffic(5) }), service("identity", 20, { active: false }), service("consumer", 30, { references: ["identity"] })]));
  const fallback = layout.nodes.find((n) => n.id === "svc:20:identity")!;
  assert.equal(fallback.status, "fallback");
  assert.match(fallback.subtitle, /^fallback/);
  const ref = layout.edges.filter((e) => e.kind === "reference");
  assert.equal(ref.length, 1);
  assert.equal(ref[0]?.to, "svc:10:identity");
});

test("a reference to a service that is not running ends in a ghost node", () => {
  const layout = layoutMap(report([service("consumer", 10, { references: ["billing", "billing", "consumer"] })]));
  const ghost = layout.nodes.filter((n) => n.kind === "missing");
  assert.equal(ghost.length, 1);
  assert.equal(ghost[0]?.serviceName, "billing");
  assert.equal(ghost[0]?.subtitle, "not running");
  assert.equal(layout.edges.filter((e) => e.kind === "reference").length, 1, "the duplicate and the self reference are ignored");
  assert.ok(layout.height >= ghost[0]!.y + ghost[0]!.height);
});

test("reference edges are dashed-layer edges on the right side and never leave the canvas", () => {
  const layout = layoutMap(report([service("a", 10, { references: ["b", "c"] }), service("b", 10, { references: ["c"] }), service("c", 20)]));
  const refs = layout.edges.filter((e) => e.kind === "reference");
  assert.equal(refs.length, 3);
  const right = layout.nodes.find((n) => n.id === "svc:10:a")!.x + SIZE.width;
  for (const e of refs) {
    assert.ok(e.points.every(([x]) => x >= right));
    assert.ok(e.points.every(([x, y]) => x <= layout.width && y <= layout.height));
  }
  const lanes = new Set(refs.map((e) => e.points[1]![0]));
  assert.equal(lanes.size, 3, "each reference gets its own lane");
});

test("collapsing an AppHost folds its services and the edges into them", () => {
  const map = report([service("a", 10, { references: ["c"] }), service("b", 10), service("c", 20)]);
  const open = layoutMap(map);
  const folded = layoutMap(map, { collapsed: new Set([10]) });
  assert.equal(folded.nodes.filter((n) => n.kind === "service").length, 1);
  assert.equal(folded.nodes.find((n) => n.id === "host:10")?.collapsed, true);
  assert.match(folded.nodes.find((n) => n.id === "host:10")!.subtitle, /2 services \(collapsed\)/);
  assert.equal(folded.edges.filter((e) => e.kind === "reference").length, 0, "the referencing service is hidden");
  assert.ok(folded.height < open.height);
});

test("a reference to a service hidden by a collapsed AppHost is not drawn as missing", () => {
  const layout = layoutMap(report([service("a", 10, { references: ["c"] }), service("c", 20)]), { collapsed: new Set([20]) });
  assert.equal(layout.nodes.filter((n) => n.kind === "missing").length, 0);
  assert.equal(layout.edges.filter((e) => e.kind === "reference").length, 0);
});

test("node text never invents data: missing traffic reads as no data or no requests", () => {
  const without = layoutMap(report([service("a", 10)]));
  assert.equal(without.nodes.find((n) => n.kind === "service")?.subtitle, "no traffic data");
  const idle = layoutMap(report([service("a", 10)], { trafficAvailable: true, windowSeconds: 60 }));
  assert.equal(idle.nodes.find((n) => n.kind === "service")?.subtitle, "no requests");
  const busy = layoutMap(report([service("a", 10, { traffic: traffic(2.5, 1) })], { trafficAvailable: true, windowSeconds: 60 }));
  assert.equal(busy.nodes.find((n) => n.kind === "service")?.subtitle, "2.5 req/s · 20% err");
});

test("the layout is deterministic", () => {
  const map = report([service("b", 10), service("a", 10, { references: ["b"] }), service("c", 20)]);
  assert.deepEqual(layoutMap(map), layoutMap(map));
  assert.deepEqual(layoutMap(map).nodes.filter((n) => n.kind === "service").map((n) => n.title), ["a", "b", "c"]);
});

test("number formatting", () => {
  assert.equal(edgeWidth(0), 1.5);
  assert.ok(edgeWidth(1000) <= 4.5);
  assert.equal(formatRate(0), "0");
  assert.equal(formatRate(0.04), "<0.1");
  assert.equal(formatRate(3.14), "3.1");
  assert.equal(formatRate(123.4), "123");
  assert.equal(formatPercent(0), "0%");
  assert.equal(formatPercent(0.004), "<1%");
  assert.equal(formatPercent(0.256), "26%");
});

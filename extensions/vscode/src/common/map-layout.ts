import type { MapReport, MapService } from "./protocol.ts";

/**
 * Layout of the workspace map: three fixed columns (gateway, AppHosts, services) drawn left to right with
 * orthogonal connectors, like a network topology. Pure data in, pure data out, so it is testable without a
 * browser. Declared references are a second, dashed layer along the right side because a call graph is not a tree.
 */

export const SIZE = { width: 176, height: 46, columnGap: 96, rowGap: 14, groupGap: 22, padding: 24, lane: 9 } as const;

export type NodeKind = "gateway" | "appHost" | "service" | "missing";
export type NodeStatus = "running" | "stopped" | "fallback" | "missing";
export type EdgeTone = "idle" | "traffic" | "error";

export interface LayoutNode {
  id: string;
  kind: NodeKind;
  x: number;
  y: number;
  width: number;
  height: number;
  title: string;
  subtitle: string;
  status: NodeStatus;
  /** Set for service and missing nodes: the lookup key the host resolves to a URL. */
  serviceName?: string;
  /** Set for AppHost nodes. */
  appHostPid?: number;
  collapsed?: boolean;
}

export interface LayoutEdge {
  id: string;
  kind: "tree" | "reference";
  from: string;
  to: string;
  points: ReadonlyArray<readonly [number, number]>;
  width: number;
  tone: EdgeTone;
  /** Where a branch splits off, drawn as a dot. */
  junction?: readonly [number, number];
}

export interface MapLayout {
  nodes: LayoutNode[];
  edges: LayoutEdge[];
  width: number;
  height: number;
}

export interface LayoutOptions {
  /** AppHosts (by pid) whose services are folded away. */
  collapsed?: ReadonlySet<number>;
}

/** 1.5 px without traffic up to 4.5 px at about 100 requests per second. */
export function edgeWidth(perSecond: number): number {
  return 1.5 + 3 * Math.min(1, Math.log10(1 + Math.max(0, perSecond)) / 2);
}

export function formatRate(perSecond: number): string {
  if (perSecond <= 0) {
    return "0";
  }
  if (perSecond < 0.1) {
    return "<0.1";
  }
  return perSecond < 10 ? perSecond.toFixed(1) : String(Math.round(perSecond));
}

export function formatPercent(rate: number): string {
  const percent = rate * 100;
  if (percent <= 0) {
    return "0%";
  }
  return percent < 1 ? "<1%" : `${Math.round(percent)}%`;
}

interface Load {
  perSecond: number;
  errors: number;
}

function toneOf(load: Load | undefined): EdgeTone {
  if (!load) {
    return "idle";
  }
  if (load.errors > 0) {
    return "error";
  }
  return load.perSecond > 0 ? "traffic" : "idle";
}

function serviceLoad(service: MapService): Load | undefined {
  return service.active && service.traffic ? { perSecond: service.traffic.perSecond, errors: service.traffic.errors } : undefined;
}

function sumLoads(loads: Array<Load | undefined>): Load | undefined {
  const present = loads.filter((l): l is Load => l !== undefined);
  return present.length === 0 ? undefined : { perSecond: present.reduce((s, l) => s + l.perSecond, 0), errors: present.reduce((s, l) => s + l.errors, 0) };
}

function serviceSubtitle(map: MapReport, service: MapService): string {
  if (!service.active) {
    return `fallback · pid ${service.appHostPid}`;
  }
  if (service.traffic) {
    return `${formatRate(service.traffic.perSecond)} req/s · ${formatPercent(service.traffic.errorRate)} err`;
  }
  return map.trafficAvailable ? "no requests" : "no traffic data";
}

function elbow(from: LayoutNode, to: LayoutNode): Array<readonly [number, number]> {
  const x1 = from.x + from.width;
  const y1 = from.y + from.height / 2;
  const x2 = to.x;
  const y2 = to.y + to.height / 2;
  const xm = x1 + SIZE.columnGap / 2;
  return [
    [x1, y1],
    [xm, y1],
    [xm, y2],
    [x2, y2],
  ];
}

const MAX_LANES = 8;

interface VisibleService {
  service: MapService;
  node: LayoutNode;
}

interface AppHostGroup {
  node: LayoutNode;
  services: MapService[];
}

interface Columns {
  x0: number;
  x1: number;
  x2: number;
}

function plural(count: number, noun: string): string {
  return `${count} ${noun}${count === 1 ? "" : "s"}`;
}

function serviceNode(map: MapReport, service: MapService, x: number, y: number): LayoutNode {
  return {
    id: `svc:${service.appHostPid}:${service.name}`,
    kind: "service",
    x,
    y,
    width: SIZE.width,
    height: SIZE.height,
    title: service.name,
    subtitle: serviceSubtitle(map, service),
    status: service.active ? "running" : "fallback",
    serviceName: service.name,
  };
}

interface Placed {
  nodes: LayoutNode[];
  serviceNodes: Map<string, LayoutNode>; // active node of each visible service name
  visibleServices: VisibleService[];
  hiddenNames: Set<string>; // active services folded away with their AppHost
  groups: AppHostGroup[];
  y: number;
}

/** Places each AppHost with its services stacked beside it. */
function placeAppHosts(map: MapReport, collapsed: ReadonlySet<number>, columns: Columns): Placed {
  const placed: Placed = { nodes: [], serviceNodes: new Map(), visibleServices: [], hiddenNames: new Set(), groups: [], y: SIZE.padding };
  for (const appHost of map.appHosts) {
    const services = map.services.filter((s) => s.appHostPid === appHost.pid).sort((a, b) => a.name.localeCompare(b.name, "en"));
    const isCollapsed = collapsed.has(appHost.pid);
    const shown = isCollapsed ? [] : services;
    if (isCollapsed) {
      for (const s of services.filter((x) => x.active)) {
        placed.hiddenNames.add(s.name);
      }
    }
    const stack = Math.max(SIZE.height, shown.length * (SIZE.height + SIZE.rowGap) - SIZE.rowGap);
    shown.forEach((service, index) => {
      const node = serviceNode(map, service, columns.x2, placed.y + index * (SIZE.height + SIZE.rowGap));
      placed.nodes.push(node);
      placed.visibleServices.push({ service, node });
      if (service.active) {
        placed.serviceNodes.set(service.name, node);
      }
    });
    const count = plural(services.length, "service");
    const hostNode: LayoutNode = {
      id: `host:${appHost.pid}`,
      kind: "appHost",
      x: columns.x1,
      y: placed.y + (stack - SIZE.height) / 2,
      width: SIZE.width,
      height: SIZE.height,
      title: `AppHost ${appHost.pid}`,
      subtitle: isCollapsed ? `${count} (collapsed)` : count,
      status: "running",
      appHostPid: appHost.pid,
      collapsed: isCollapsed,
    };
    placed.nodes.push(hostNode);
    placed.groups.push({ node: hostNode, services });
    placed.y += stack + SIZE.groupGap;
  }
  return placed;
}

/** References to services that are not running get a ghost node at the end of the services column. */
function placeMissing(map: MapReport, placed: Placed, x: number): Map<string, LayoutNode> {
  const missing = new Map<string, LayoutNode>();
  const isUnknown = (service: MapService, name: string) =>
    name !== service.name && !placed.serviceNodes.has(name) && !placed.hiddenNames.has(name) && !map.services.some((s) => s.name === name) && !missing.has(name);
  for (const { service } of placed.visibleServices.filter((v) => v.service.active)) {
    for (const name of service.references) {
      if (!isUnknown(service, name)) {
        continue;
      }
      const node: LayoutNode = {
        id: `missing:${name}`,
        kind: "missing",
        x,
        y: placed.y,
        width: SIZE.width,
        height: SIZE.height,
        title: name,
        subtitle: "not running",
        status: "missing",
        serviceName: name,
      };
      placed.y += SIZE.height + SIZE.rowGap;
      missing.set(name, node);
      placed.nodes.push(node);
    }
  }
  return missing;
}

function gatewayNodeOf(map: MapReport, groups: AppHostGroup[], x: number): LayoutNode {
  const centers = groups.map((g) => g.node.y + g.node.height / 2);
  const y = centers.length > 0 ? centers.reduce((sum, c) => sum + c, 0) / centers.length - SIZE.height / 2 : SIZE.padding;
  const gateway = map.gateway;
  return {
    id: "gateway",
    kind: "gateway",
    x,
    y,
    width: SIZE.width,
    height: SIZE.height,
    title: "Gateway",
    subtitle: gateway.running ? `:${gateway.port ?? "?"} · *.${gateway.domain}` : "not running",
    status: gateway.running ? "running" : "stopped",
  };
}

function treeEdge(from: LayoutNode, to: LayoutNode, load: Load | undefined, branches: number): LayoutEdge {
  const points = elbow(from, to);
  return {
    id: `edge:${from.id}:${to.id}`,
    kind: "tree",
    from: from.id,
    to: to.id,
    points,
    width: edgeWidth(load?.perSecond ?? 0),
    tone: toneOf(load),
    ...(branches > 1 ? { junction: points[1] } : {}),
  };
}

/** Tree edges: gateway to every AppHost, AppHost to each of its visible services. Width and tone follow the traffic below the edge. */
function treeEdges(gateway: LayoutNode, placed: Placed): LayoutEdge[] {
  const edges: LayoutEdge[] = [];
  for (const { node, services } of placed.groups) {
    edges.push(treeEdge(gateway, node, sumLoads(services.map(serviceLoad)), placed.groups.length));
    const shown = placed.visibleServices.filter((v) => v.service.appHostPid === node.appHostPid);
    for (const { service, node: target } of shown) {
      edges.push(treeEdge(node, target, serviceLoad(service), shown.length));
    }
  }
  return edges;
}

/** Declared references: a dashed hop along the right side of the services column. */
function referenceEdges(placed: Placed, missing: Map<string, LayoutNode>, x2: number): { edges: LayoutEdge[]; lanes: number } {
  const edges: LayoutEdge[] = [];
  const right = x2 + SIZE.width;
  let lane = 0;
  for (const { service, node } of placed.visibleServices.filter((v) => v.service.active)) {
    for (const name of new Set(service.references)) {
      const target = placed.serviceNodes.get(name) ?? missing.get(name);
      if (!target || target === node) {
        continue;
      }
      const laneX = right + SIZE.lane * 2 + (lane % MAX_LANES) * SIZE.lane;
      lane++;
      const sy = node.y + node.height / 2;
      const ty = target.y + target.height / 2;
      edges.push({
        id: `ref:${node.id}:${target.id}`,
        kind: "reference",
        from: node.id,
        to: target.id,
        points: [
          [right, sy],
          [laneX, sy],
          [laneX, ty],
          [right, ty],
        ],
        width: 1.25,
        tone: "idle",
      });
    }
  }
  return { edges, lanes: lane };
}

export function layoutMap(map: MapReport, options: LayoutOptions = {}): MapLayout {
  const x0 = SIZE.padding;
  const x1 = x0 + SIZE.width + SIZE.columnGap;
  const x2 = x1 + SIZE.width + SIZE.columnGap;
  const columns: Columns = { x0, x1, x2 };

  const placed = placeAppHosts(map, options.collapsed ?? new Set<number>(), columns);
  const missing = placeMissing(map, placed, x2);
  const bottom = Math.max(placed.y - (missing.size > 0 ? SIZE.rowGap : SIZE.groupGap), SIZE.padding + SIZE.height);

  const gateway = gatewayNodeOf(map, placed.groups, x0);
  const references = referenceEdges(placed, missing, x2);
  const laneSpace = references.lanes > 0 ? SIZE.lane * 2 + Math.min(references.lanes, MAX_LANES) * SIZE.lane : 0;
  return {
    nodes: [gateway, ...placed.nodes],
    edges: [...treeEdges(gateway, placed), ...references.edges],
    width: x2 + SIZE.width + laneSpace + SIZE.padding,
    height: bottom + SIZE.padding,
  };
}

import { formatPercent, formatRate, layoutMap, type EdgeTone, type LayoutEdge, type LayoutNode, type MapLayout } from "../common/map-layout.ts";
import { isFromHost } from "../common/host-origin.ts";
import type { HostToMapWebview, MapMessage, MapViewState } from "../common/messages.ts";
import type { MapReport, MapService } from "../common/protocol.ts";

declare function acquireVsCodeApi(): { postMessage(message: unknown): void };
const vscode = acquireVsCodeApi();
const SVG = "http://www.w3.org/2000/svg";

const root = document.getElementById("app") as HTMLElement;

/** Strings come from a directory any local process can write: only ever text nodes and attribute values, never markup. */
function el<K extends keyof HTMLElementTagNameMap>(tag: K, className?: string, text?: string): HTMLElementTagNameMap[K] {
  const node = document.createElement(tag);
  if (className) {
    node.className = className;
  }
  if (text !== undefined) {
    node.textContent = text;
  }
  return node;
}

function svg<K extends keyof SVGElementTagNameMap>(tag: K, attributes: Record<string, string | number> = {}, className?: string): SVGElementTagNameMap[K] {
  const node = document.createElementNS(SVG, tag);
  for (const [name, value] of Object.entries(attributes)) {
    node.setAttribute(name, String(value));
  }
  if (className) {
    node.setAttribute("class", className);
  }
  return node;
}

function send(message: MapMessage): void {
  vscode.postMessage(message);
}

function truncate(text: string, max: number): string {
  return text.length > max ? `${text.slice(0, max - 1)}…` : text;
}

// ---- view state that survives refreshes -------------------------------------------------------------------------

let latest: MapViewState = {};
const collapsed = new Set<number>();
let selected: string | undefined;
let view = { x: 0, y: 0, k: 1 };
let fitted = false;
let refit = false;
let drag: { x: number; y: number; vx: number; vy: number; moved: boolean } | undefined;
let justDragged = false;

let viewport: SVGGElement | undefined;
let canvas: HTMLElement | undefined;
let currentLayout: MapLayout | undefined;

function applyView(): void {
  viewport?.setAttribute("transform", `translate(${view.x} ${view.y}) scale(${view.k})`);
}

function fit(): void {
  if (!canvas || !currentLayout) {
    return;
  }
  const box = canvas.getBoundingClientRect();
  if (box.width === 0 || box.height === 0) {
    return;
  }
  const k = Math.min(box.width / currentLayout.width, box.height / currentLayout.height, 1.25);
  view = { k, x: (box.width - currentLayout.width * k) / 2, y: Math.max(0, (box.height - currentLayout.height * k) / 2) };
  applyView();
}

// ---- drawing ----------------------------------------------------------------------------------------------------

function edgeElement(edge: LayoutEdge): SVGElement {
  const group = svg("g");
  const tone: EdgeTone = edge.tone;
  group.append(svg("polyline", { points: edge.points.map(([x, y]) => `${x},${y}`).join(" "), "stroke-width": edge.width, fill: "none", "stroke-linejoin": "round" }, `edge ${edge.kind} ${tone}`));
  if (edge.junction) {
    group.append(svg("circle", { cx: edge.junction[0], cy: edge.junction[1], r: 3 }, `junction ${tone}`));
  }
  return group;
}

function describe(node: LayoutNode): string {
  return `${node.title}, ${node.subtitle}`;
}

function activate(node: LayoutNode): void {
  if (node.kind === "appHost" && node.appHostPid !== undefined) {
    if (!collapsed.delete(node.appHostPid)) {
      collapsed.add(node.appHostPid);
      // A folded-away service cannot stay selected.
      const folded = latest.map?.services.some((s) => s.name === selected && s.active && s.appHostPid === node.appHostPid) === true;
      if (folded) {
        selected = undefined;
        refit = true;
      }
    }
    render();
  } else if ((node.kind === "service" || node.kind === "missing") && node.serviceName) {
    refit = (selected === undefined) !== (node.serviceName === undefined); // the details panel opens: the canvas gets narrower
    selected = node.serviceName;
    render();
  }
}

function nodeElement(node: LayoutNode): SVGElement {
  const isSelected = node.serviceName !== undefined && node.serviceName === selected && node.kind !== "appHost";
  const interactive = node.kind !== "gateway";
  const group = svg("g", { transform: `translate(${node.x} ${node.y})` }, `node ${node.kind} ${node.status}${isSelected ? " selected" : ""}${interactive ? " interactive" : ""}`);
  if (interactive) {
    group.setAttribute("tabindex", "0");
    group.setAttribute("role", "button");
    group.setAttribute("aria-label", describe(node));
    group.addEventListener("click", (event) => {
      event.stopPropagation();
      activate(node);
    });
    group.addEventListener("keydown", (event) => {
      if (event.key === "Enter" || event.key === " ") {
        event.preventDefault();
        activate(node);
      }
    });
  }
  group.append(svg("title"));
  group.querySelector("title")!.textContent = describe(node);
  group.append(svg("rect", { width: node.width, height: node.height, rx: 6 }, "box"));
  group.append(svg("circle", { cx: 14, cy: 16, r: 4 }, "dot"));
  const title = svg("text", { x: 26, y: 20 }, "title");
  title.textContent = truncate(node.title, 22);
  const subtitle = svg("text", { x: 14, y: 36 }, "subtitle");
  subtitle.textContent = truncate(node.subtitle, 28);
  group.append(title, subtitle);
  return group;
}

function drawMap(map: MapReport): HTMLElement {
  currentLayout = layoutMap(map, { collapsed });
  const holder = el("div", "canvas");
  canvas = holder;
  const surface = svg("svg", { width: "100%", height: "100%", role: "group", "aria-label": "Workspace map" });
  viewport = svg("g");
  for (const edge of currentLayout.edges.filter((e) => e.kind === "reference")) {
    viewport.append(edgeElement(edge));
  }
  // Busier tones last, so a red edge is not painted over by a blue one where they share a trunk.
  const rank: Record<EdgeTone, number> = { idle: 0, traffic: 1, error: 2 };
  for (const edge of currentLayout.edges.filter((e) => e.kind === "tree").sort((a, b) => rank[a.tone] - rank[b.tone])) {
    viewport.append(edgeElement(edge));
  }
  for (const node of currentLayout.nodes) {
    viewport.append(nodeElement(node));
  }
  surface.append(viewport);
  surface.addEventListener("wheel", (event) => {
    event.preventDefault();
    const box = surface.getBoundingClientRect();
    const px = event.clientX - box.left;
    const py = event.clientY - box.top;
    const k = Math.min(2.5, Math.max(0.25, view.k * (event.deltaY < 0 ? 1.1 : 1 / 1.1)));
    view = { k, x: px - ((px - view.x) / view.k) * k, y: py - ((py - view.y) / view.k) * k };
    applyView();
  }, { passive: false });
  surface.addEventListener("pointerdown", (event) => {
    // The pointer is captured only once it really drags; capturing on press would retarget the click away from the node.
    drag = { x: event.clientX, y: event.clientY, vx: view.x, vy: view.y, moved: false };
  });
  surface.addEventListener("pointermove", (event) => {
    if (drag) {
      if (!drag.moved && Math.abs(event.clientX - drag.x) + Math.abs(event.clientY - drag.y) > 4) {
        drag.moved = true;
        surface.setPointerCapture(event.pointerId);
      }
      if (drag.moved) {
        view = { ...view, x: drag.vx + event.clientX - drag.x, y: drag.vy + event.clientY - drag.y };
        applyView();
      }
    }
  });
  const stop = (): void => {
    justDragged = drag?.moved === true;
    drag = undefined;
    setTimeout(() => {
      justDragged = false;
    }, 0);
  };
  surface.addEventListener("pointerup", stop);
  surface.addEventListener("pointercancel", stop);
  surface.addEventListener("click", () => {
    if (!justDragged && selected !== undefined) {
      selected = undefined;
      refit = true;
      render();
    }
  });
  holder.append(surface);
  return holder;
}

// ---- details of the selected service ----------------------------------------------------------------------------

function line(label: string, value: string): HTMLElement {
  const row = el("div", "kv");
  row.append(el("span", "k", label), el("span", "v", value));
  return row;
}

function details(map: MapReport, name: string): HTMLElement {
  const aside = el("aside", "details");
  const entries = map.services.filter((s) => s.name === name);
  aside.append(el("h2", undefined, name));
  const active: MapService | undefined = entries.find((s) => s.active) ?? entries[0];
  if (!active) {
    aside.append(el("p", "muted", "Not running. Another service declares it calls this name."));
    const users = map.services.filter((s) => s.active && s.references.includes(name)).map((s) => s.name);
    if (users.length > 0) {
      aside.append(line("Called by", users.join(", ")));
    }
    return aside;
  }
  aside.append(line("Stable URL", active.stableUrl));
  const buttons = el("div", "buttons");
  const open = el("button", "primary", "Open");
  open.addEventListener("click", () => send({ type: "openService", name }));
  const copy = el("button", undefined, "Copy URL");
  copy.addEventListener("click", () => send({ type: "copyUrl", name }));
  buttons.append(open, copy);
  aside.append(buttons);
  if (active.traffic) {
    aside.append(
      line("Requests", `${active.traffic.requests} in the last ${map.windowSeconds ?? "?"} s`),
      line("Rate", `${formatRate(active.traffic.perSecond)} req/s`),
      line("Errors (5xx)", `${active.traffic.errors} (${formatPercent(active.traffic.errorRate)})`),
    );
  } else {
    aside.append(line("Traffic", map.trafficAvailable ? "no requests in the window" : "not available (gateway not running or not answering)"));
  }
  aside.append(line("Calls", active.references.length > 0 ? active.references.join(", ") : "nothing declared"));
  const callers = map.services.filter((s) => s.active && s.references.includes(name)).map((s) => s.name);
  aside.append(line("Called by", callers.length > 0 ? callers.join(", ") : "nothing declared"));
  for (const entry of entries) {
    const label = entry.active ? "AppHost (active)" : "AppHost (fallback)";
    aside.append(line(label, `pid ${entry.appHostPid}`), line("Endpoints", [entry.https, entry.http].filter((v): v is string => Boolean(v)).join("  ") || "none"));
  }
  return aside;
}

// ---- page -------------------------------------------------------------------------------------------------------

function toolbar(state: MapViewState): HTMLElement {
  const bar = el("div", "toolbar");
  const refresh = el("button", "primary", "Refresh");
  refresh.addEventListener("click", () => send({ type: "refresh" }));
  const fitButton = el("button", undefined, "Fit");
  fitButton.addEventListener("click", fit);
  bar.append(refresh, fitButton);
  const status = el("span", "status");
  if (state.error) {
    status.classList.add("stale");
    status.textContent = state.map ? "Showing the last answer; the latest refresh failed." : "";
  } else if (state.updatedUtc) {
    status.textContent = `Updated ${new Date(state.updatedUtc).toLocaleTimeString()}`;
  }
  bar.append(status);
  const legend = el("span", "legend");
  legend.textContent = "Line width = requests per second · red = server errors · dashed = declared call · click an AppHost to fold it";
  bar.append(legend);
  return bar;
}

function render(): void {
  const state = latest;
  root.replaceChildren();
  viewport = undefined;
  canvas = undefined;
  currentLayout = undefined;
  root.append(toolbar(state));
  if (!state.map) {
    const box = el("div", "banner");
    box.append(el("div", "name", state.error ? "The map is unknown" : "Loading…"), el("div", "muted", state.error ?? "Reading the workspace."));
    root.append(box);
    return;
  }
  if (state.error) {
    const box = el("div", "banner");
    box.append(el("div", "name", "Stale"), el("div", "muted", state.error));
    root.append(box);
  }
  const body = el("div", "body");
  if (state.map.services.length === 0 && state.map.appHosts.length === 0) {
    body.append(el("div", "empty", state.map.gateway.running ? "No services are running. Start an AppHost that calls PublishToWorkspace, or use Up." : "The gateway and every AppHost are stopped."));
  }
  body.append(drawMap(state.map));
  if (selected !== undefined) {
    body.append(details(state.map, selected));
  }
  root.append(body);
  if (!fitted || refit) {
    fitted = true;
    refit = false;
    fit();
  } else {
    applyView();
  }
}

window.addEventListener("message", (event: MessageEvent<HostToMapWebview>) => {
  if (!isFromHost({ fromParentFrame: event.source === window.parent, origin: event.origin, hostOrigin: window.location.ancestorOrigins?.[0] })) {
    return;
  }
  if (event.data?.type === "map") {
    latest = event.data.state;
    render();
  }
});
window.addEventListener("resize", () => {
  if (!fitted || !currentLayout) {
    return;
  }
  applyView();
});
render();

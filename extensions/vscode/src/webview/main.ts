import type { DoctorCheck } from "../common/protocol.ts";
import { isFromHost } from "../common/host-origin.ts";
import { commandForFix, type HostToWebview, type ViewState, type WebviewCommand } from "../common/messages.ts";

declare function acquireVsCodeApi(): { postMessage(message: unknown): void };
const vscode = acquireVsCodeApi();
const app = document.getElementById("app") as HTMLElement;

/** All data is untrusted (it comes from a directory any local process can write): text nodes only, never innerHTML. */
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

function button(label: string, command: WebviewCommand, busy: boolean, primary = false): HTMLButtonElement {
  const b = el("button", primary ? "primary" : undefined, label);
  b.disabled = busy;
  b.addEventListener("click", () => vscode.postMessage({ type: command }));
  return b;
}

const ICON: Record<DoctorCheck["status"], string> = { ok: "\u2714", warning: "\u26A0", failed: "\u2716" };
const FIX_LABEL: Record<NonNullable<DoctorCheck["fix"]>, string> = { init: "Run init\u2026", trust: "Run trust\u2026", start: "Start gateway", up: "Run up" };

function banner(title: string, detail: string): HTMLElement {
  const box = el("div", "banner");
  box.append(el("div", "name", title), el("div", "detail", detail));
  return box;
}

function renderChecks(state: ViewState): void {
  app.append(el("h3", undefined, "Checks"));
  if (state.busy && !state.doctor) {
    app.append(el("div", "detail", "Running checks\u2026"));
    return;
  }
  if (!state.doctor) {
    app.append(el("div", "detail", state.contractError ? "Unknown: the answer was not understood." : "No result yet."));
    return;
  }
  for (const check of state.doctor.checks) {
    const row = el("div", "row");
    row.append(el("div", `icon ${check.status}`, ICON[check.status]));
    const body = el("div", "grow");
    body.append(el("div", "name", check.name), el("div", "detail", check.detail));
    if (check.fix) {
      body.append(button(FIX_LABEL[check.fix], commandForFix(check.fix), state.busy));
    }
    row.append(body);
    app.append(row);
  }
}

function settingRow(label: string, overriddenBy: string | undefined, change: WebviewCommand, busy: boolean): HTMLElement {
  const row = el("div", "row");
  const body = el("div", "grow");
  body.append(el("div", "name", label));
  if (overriddenBy) {
    body.append(el("div", "detail", `Overridden by ${overriddenBy}.`));
  }
  body.append(button("Change\u2026", change, busy));
  row.append(body);
  return row;
}

function renderSettings(state: ViewState): void {
  const s = state.settings;
  if (!s) {
    return;
  }
  app.append(
    el("h3", undefined, "Settings"),
    settingRow(`Gateway port: ${s.port}`, s.portOverriddenByEnvironment ? "ASPIRE_WORKSPACE_PORT" : undefined, "changePort", state.busy),
    settingRow(`Domain: ${s.domain}`, s.domainOverriddenByEnvironment ? "ASPIRE_WORKSPACE_DOMAIN" : undefined, "changeDomain", state.busy),
    el("div", "detail", "Stored in settings.json, shared by every AppHost and the gateway."),
  );
}

function render(state: ViewState): void {
  app.replaceChildren();

  if (state.unavailable) {
    app.append(banner("Background process unavailable", state.unavailable), button("Retry", "refresh", state.busy));
    return;
  }

  const bar = el("div", "bar");
  bar.append(button("Refresh", "refresh", state.busy, true));
  bar.append(state.gateway === "running" ? button("Stop gateway", "stopGateway", state.busy) : button("Start gateway", "startGateway", state.busy));
  app.append(bar);

  if (state.contractError) {
    app.append(banner("State unknown", state.contractError));
  }
  renderChecks(state);
  renderSettings(state);
}

window.addEventListener("message", (event: MessageEvent<HostToWebview>) => {
  // Only the frame that hosts this webview may send state: check the sender and, where the browser tells us, its origin.
  if (!isFromHost({ fromParentFrame: event.source === window.parent, origin: event.origin, hostOrigin: window.location.ancestorOrigins?.[0] })) {
    return;
  }
  const message = event.data;
  if (message?.type === "state") {
    render(message.state);
  }
});
render({ gateway: "unknown", busy: true });

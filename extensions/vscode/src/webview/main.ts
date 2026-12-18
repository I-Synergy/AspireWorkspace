import type { DoctorCheck } from "../common/protocol.ts";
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

function render(state: ViewState): void {
  app.replaceChildren();

  if (state.unavailable) {
    const banner = el("div", "banner");
    banner.append(el("div", "name", "Background process unavailable"), el("div", "detail", state.unavailable));
    app.append(banner, button("Retry", "refresh", state.busy));
    return;
  }

  const bar = el("div", "bar");
  bar.append(button("Refresh", "refresh", state.busy, true));
  bar.append(state.gateway === "running" ? button("Stop gateway", "stopGateway", state.busy) : button("Start gateway", "startGateway", state.busy));
  app.append(bar);

  if (state.contractError) {
    const banner = el("div", "banner");
    banner.append(el("div", "name", "State unknown"), el("div", "detail", state.contractError));
    app.append(banner);
  }

  app.append(el("h3", undefined, "Checks"));
  if (state.busy && !state.doctor) {
    app.append(el("div", "detail", "Running checks\u2026"));
  } else if (!state.doctor) {
    app.append(el("div", "detail", state.contractError ? "Unknown: the answer was not understood." : "No result yet."));
  } else {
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

  if (state.settings) {
    const s = state.settings;
    app.append(el("h3", undefined, "Settings"));
    const portRow = el("div", "row");
    const portBody = el("div", "grow");
    portBody.append(el("div", "name", `Gateway port: ${s.port}`));
    if (s.portOverriddenByEnvironment) {
      portBody.append(el("div", "detail", "Overridden by ASPIRE_WORKSPACE_PORT."));
    }
    portBody.append(button("Change\u2026", "changePort", state.busy));
    portRow.append(portBody);
    const domainRow = el("div", "row");
    const domainBody = el("div", "grow");
    domainBody.append(el("div", "name", `Domain: ${s.domain}`));
    if (s.domainOverriddenByEnvironment) {
      domainBody.append(el("div", "detail", "Overridden by ASPIRE_WORKSPACE_DOMAIN."));
    }
    domainBody.append(button("Change\u2026", "changeDomain", state.busy));
    domainRow.append(domainBody);
    app.append(portRow, domainRow, el("div", "detail", "Stored in settings.json, shared by every AppHost and the gateway."));
  }
}

window.addEventListener("message", (event: MessageEvent<HostToWebview>) => {
  // Only the frame that hosts this webview may send state: check the sender and, where the browser tells us, its origin.
  const hostOrigin = window.location.ancestorOrigins?.[0];
  if (event.source !== window.parent || (hostOrigin !== undefined && event.origin !== hostOrigin)) {
    return;
  }
  const message = event.data;
  if (message && message.type === "state") {
    render(message.state);
  }
});
render({ gateway: "unknown", busy: true });

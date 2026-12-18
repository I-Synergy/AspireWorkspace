import type { SettingsSnapshot } from "../common/protocol.ts";

export type SettingKind = "port" | "domain";

const DOMAIN = /^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?(\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)*$/i;

/** The text of the input box validation, or undefined when the value is acceptable. */
export function validateSetting(kind: SettingKind, text: string): string | undefined {
  if (kind === "port") {
    const n = Number(text);
    return Number.isInteger(n) && n >= 1 && n <= 65535 ? undefined : "Enter a port between 1 and 65535.";
  }
  return DOMAIN.test(text.trim().replace(/^\./, "")) ? undefined : "Use dot separated labels of letters, digits and '-'.";
}

export function currentValue(kind: SettingKind, current: SettingsSnapshot): string {
  return kind === "port" ? String(current.port) : current.domain;
}

export function isOverriddenByEnvironment(kind: SettingKind, current: SettingsSnapshot): boolean {
  return kind === "port" ? current.portOverriddenByEnvironment : current.domainOverriddenByEnvironment;
}

/** What the confirmation dialog tells the user before settings.json is written. */
export function confirmationDetail(kind: SettingKind, current: SettingsSnapshot, gatewayRunning: boolean): string {
  const variable = kind === "port" ? "ASPIRE_WORKSPACE_PORT" : "ASPIRE_WORKSPACE_DOMAIN";
  const lines = [`This writes ${current.filePath}, which every AppHost, the gateway and the tools on this machine share.`];
  if (isOverriddenByEnvironment(kind, current)) {
    lines.push(`${variable} is set in the environment and still wins over this file; change it where it is set.`);
  }
  if (gatewayRunning) {
    lines.push("The running gateway keeps its old value until you restart it.");
  }
  if (kind === "domain") {
    lines.push("A new domain needs a new CA: run init afterwards, and trust again.");
  }
  return lines.join("\n\n");
}

export function savedMessage(kind: SettingKind, gatewayRunning: boolean): string {
  const restart = gatewayRunning ? "Restart the gateway to apply it. " : "";
  const next = kind === "domain" ? "Run init, then trust." : "";
  return `Saved. ${restart}${next}`.trim();
}

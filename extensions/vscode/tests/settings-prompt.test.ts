import assert from "node:assert/strict";
import { test } from "node:test";
import type { SettingsSnapshot } from "../src/common/protocol.ts";
import { confirmationDetail, savedMessage, validateSetting } from "../src/host/settings-prompt.ts";

const snapshot: SettingsSnapshot = {
  domain: "dev.localhost",
  port: 443,
  crlPort: 18443,
  fileDomain: null,
  filePort: null,
  domainOverriddenByEnvironment: false,
  portOverriddenByEnvironment: true,
  filePath: "C:/data/settings.json",
};

test("port and domain input is validated", () => {
  assert.equal(validateSetting("port", "8443"), undefined);
  assert.match(validateSetting("port", "0") ?? "", /between 1 and 65535/);
  assert.match(validateSetting("port", "x") ?? "", /between 1 and 65535/);
  assert.equal(validateSetting("domain", "dev.localhost"), undefined);
  assert.match(validateSetting("domain", "bad domain") ?? "", /labels/);
});

test("the confirmation names the file, the override and the follow-up steps", () => {
  const port = confirmationDetail("port", snapshot, true);
  assert.match(port, /settings\.json/);
  assert.match(port, /ASPIRE_WORKSPACE_PORT/);
  assert.match(port, /restart/);
  assert.match(confirmationDetail("domain", snapshot, false), /new CA/);
  assert.equal(savedMessage("domain", false), "Saved. Run init, then trust.");
  assert.equal(savedMessage("port", true), "Saved. Restart the gateway to apply it.");
});

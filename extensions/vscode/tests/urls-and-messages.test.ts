import assert from "node:assert/strict";
import { test } from "node:test";
import { commandForFix, parseWebviewMessage, WEBVIEW_COMMANDS } from "../src/common/messages.ts";
import { isSafeUrl } from "../src/common/urls.ts";

test("only local http(s) URLs are safe to open", () => {
  assert.equal(isSafeUrl("https://identity.dev.localhost"), true);
  assert.equal(isSafeUrl("https://localhost:5001/path"), true);
  assert.equal(isSafeUrl("http://127.0.0.1:8080"), true);
  assert.equal(isSafeUrl("https://[::1]:443"), true);
  assert.equal(isSafeUrl("https://example.com"), false);
  assert.equal(isSafeUrl("https://localhost.evil.com"), false);
  assert.equal(isSafeUrl("file:///c:/windows/system32/calc.exe"), false);
  assert.equal(isSafeUrl("javascript:alert(1)"), false);
  assert.equal(isSafeUrl("not a url"), false);
  assert.equal(isSafeUrl(null), false);
});

test("the webview can only send the closed command set, without arguments", () => {
  for (const type of WEBVIEW_COMMANDS) {
    assert.equal(parseWebviewMessage({ type }), type);
  }
  assert.equal(parseWebviewMessage({ type: "runTrust", args: ["--yes"] }), "runTrust"); // extra fields are ignored
  assert.equal(parseWebviewMessage({ type: "exec" }), undefined);
  assert.equal(parseWebviewMessage({ type: "runTrust --yes" }), undefined);
  assert.equal(parseWebviewMessage("runTrust"), undefined);
  assert.equal(parseWebviewMessage(null), undefined);
});

test("no webview command carries --yes or any argument surface", () => {
  assert.ok(WEBVIEW_COMMANDS.every((c) => /^[a-zA-Z]+$/.test(c)));
  assert.equal(commandForFix("init"), "runInit");
  assert.equal(commandForFix("trust"), "runTrust");
  assert.equal(commandForFix("start"), "startGateway");
  assert.equal(commandForFix("up"), "runUp");
});

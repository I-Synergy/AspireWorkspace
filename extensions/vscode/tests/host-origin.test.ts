import { test } from "node:test";
import assert from "node:assert/strict";
import { isFromHost } from "../src/common/host-origin.ts";

const host = "vscode-webview://abc";

test("accepts a message whose origin is the hosting frame, even when source is not window.parent", () => {
  assert.equal(isFromHost({ fromParentFrame: false, origin: host, hostOrigin: host }), true);
});

test("rejects a message from another origin, even from the parent frame", () => {
  assert.equal(isFromHost({ fromParentFrame: true, origin: "https://evil.example", hostOrigin: host }), false);
});

test("without ancestor origins it falls back to the parent frame", () => {
  assert.equal(isFromHost({ fromParentFrame: true, origin: "x", hostOrigin: undefined }), true);
  assert.equal(isFromHost({ fromParentFrame: false, origin: "x", hostOrigin: undefined }), false);
});

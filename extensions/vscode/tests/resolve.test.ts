import assert from "node:assert/strict";
import { win32 } from "node:path";
import { test } from "node:test";
import { resolveExecutable } from "../src/host/resolve.ts";

const join = win32.join;

test("finds the tool on PATH with a Windows extension", () => {
  const hit = join("C:\\bin", "aspire-workspace.EXE");
  const found = resolveExecutable("aspire-workspace", { PATH: "C:\\other;C:\\bin", PATHEXT: ".EXE;.CMD" }, "win32", "C:\\Users\\u", (p) => p === hit);
  assert.equal(found, hit);
});

test("falls back to the default dotnet tools folder when PATH misses it", () => {
  const hit = join("C:\\Users\\u", ".dotnet", "tools", "aspire-workspace.EXE");
  const found = resolveExecutable("aspire-workspace", { PATH: "C:\\other", PATHEXT: ".EXE" }, "win32", "C:\\Users\\u", (p) => p === hit);
  assert.equal(found, hit);
});

test("returns undefined when the command exists nowhere", () => {
  assert.equal(resolveExecutable("aspire-workspace", { PATH: "C:\\other" }, "win32", "C:\\Users\\u", () => false), undefined);
});

test("an explicit path is checked, not searched", () => {
  assert.equal(resolveExecutable("C:\\tools\\aw.exe", {}, "win32", "C:\\Users\\u", (p) => p === "C:\\tools\\aw.exe"), "C:\\tools\\aw.exe");
  assert.equal(resolveExecutable("C:\\tools\\aw.exe", {}, "win32", "C:\\Users\\u", () => false), undefined);
});

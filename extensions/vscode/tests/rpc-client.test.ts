import assert from "node:assert/strict";
import { PassThrough } from "node:stream";
import { test } from "node:test";
import { RpcClient, RpcError, type RpcClientOptions } from "../src/common/rpc-client.ts";

function pair(options: RpcClientOptions = {}) {
  const toServer = new PassThrough();
  const fromServer = new PassThrough();
  const client = new RpcClient(toServer, fromServer, options);
  const requests: Record<string, unknown>[] = [];
  toServer.setEncoding("utf8");
  toServer.on("data", (chunk: string) => {
    for (const line of chunk.split("\n").filter(Boolean)) {
      requests.push(JSON.parse(line) as Record<string, unknown>);
    }
  });
  const send = (frame: unknown) => fromServer.write(JSON.stringify(frame) + "\n");
  return { client, requests, send, fromServer };
}

const tick = () => new Promise((resolve) => setImmediate(resolve));

test("ready frame resolves ready()", async () => {
  const { client, send } = pair();
  send({ ready: true, protocol: 1 });
  await assert.doesNotReject(client.ready());
});

test("a response is matched to its request by id", async () => {
  const { client, requests, send } = pair();
  const first = client.call("status");
  const second = client.call("services", { a: 1 });
  await tick();
  assert.deepEqual(requests.map((r) => r["method"]), ["status", "services"]);
  send({ id: requests[1]?.["id"], ok: true, value: ["b"] });
  send({ id: requests[0]?.["id"], ok: true, value: { a: "a" } });
  assert.deepEqual(await second, ["b"]);
  assert.deepEqual(await first, { a: "a" });
});

test("an error frame rejects with its stable code", async () => {
  const { client, requests, send } = pair();
  const call = client.call("settings.set", {});
  await tick();
  send({ id: requests[0]?.["id"], ok: false, error: { code: "invalid-params", message: "bad" } });
  await assert.rejects(call, (e: unknown) => e instanceof RpcError && e.code === "invalid-params" && e.message === "bad");
});

test("frames split across chunks and stray output are handled", async () => {
  const events: string[] = [];
  const { client, requests, fromServer } = pair({ onEvent: (n) => events.push(n) });
  const call = client.call("status");
  await tick();
  const answer = JSON.stringify({ id: requests[0]?.["id"], ok: true, value: 1 });
  fromServer.write('garbage line\n{"event":"chan');
  fromServer.write('ged"}\n');
  fromServer.write(answer.slice(0, 10));
  fromServer.write(answer.slice(10) + "\n");
  assert.equal(await call, 1);
  assert.deepEqual(events, ["changed"]);
});

test("timeout rejects and asks the server to cancel", async () => {
  const { client, requests } = pair({ requestTimeoutMs: 20 });
  await assert.rejects(client.call("doctor"), (e: unknown) => e instanceof RpcError && e.code === "timeout");
  await tick();
  assert.ok(requests.some((r) => r["method"] === "cancel"));
});

test("when the process ends, outstanding and later calls reject", async () => {
  const { client, fromServer } = pair();
  const pending = client.call("status");
  fromServer.end();
  await assert.rejects(pending, (e: unknown) => e instanceof RpcError && e.code === "closed");
  await assert.rejects(client.call("status"), (e: unknown) => e instanceof RpcError && e.code === "closed");
  assert.equal(client.isClosed, true);
});

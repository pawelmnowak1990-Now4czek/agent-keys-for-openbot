#!/usr/bin/env node
// A stand-in for OpenBot's local interface, for the tests and the preview. It never connects to OpenBot.
//
//   GET /v1/agents  -> [{id, name, status, turnStartedAt, queuedMessages, routines}], as OpenBot 0.96.6
//   GET  /v1/agents/:id/avatar?size=n              -> a PNG, as OpenBot 0.97, for an agent with an "avatarVersion"
//   GET  /v1/agents/:id/pending                    -> {prompts, approvals, browserTakeovers}
//   POST /v1/agents/:id/approvals/:request/respond -> 200, or 409 for a request that is gone
//   POST /v1/agents/:id/prompts/:request/answer    -> the same
//   POST /v1/agents/:id/messages {text, clientMessageId} -> 202
// A wrong token gives 401, any other method 405, any other path 404. Like OpenBot, it accepts only "Host: 127.0.0.1:<port>".
//
// Usage: node tools/mock-openbot.mjs <folder>     writes the files "url" and "token" there, stops when stdin closes
// The tests control it, without a token:
//   GET  /mock/requests                            -> all /v1 requests
//   POST /mock/agents   [{id, name, status?, turnStartedAt?}]
//   POST /mock/pending  {agentId: {prompts, approvals, browserTakeovers}}
//   POST /mock/avatars {agentId: {size: base64}}  -> these pictures instead of a square in the colour of the version
//   POST /mock/slow     {ms}                       -> an answer takes this long
//   POST /mock/fail-pending [agentId]            -> /pending of these agents gives 500
//   POST /mock/slow-pending {ms}               -> what an agent waits for takes this long
//   POST /mock/old      {}                         -> no status fields, as OpenBot before 0.96.6
//   POST /mock/restart                             -> new token, as after a restart of OpenBot
//   POST /mock/fail     {status}                   -> all /v1 requests give this status; 0 = normal
import { randomBytes } from "node:crypto";
import { mkdirSync, writeFileSync } from "node:fs";
import { createServer } from "node:http";
import { join } from "node:path";
import { crc32, deflateSync } from "node:zlib";

const dir = process.argv[2];
let token, port;
let agents = [];
let failing = 0;
let old = false;
let pending = {};
let avatars = {};
let slow = 0;
let slowPending = 0;
let failPending = [];
const requests = [];

const newToken = () => {
  token = `mock-${randomBytes(12).toString("hex")}`;
  writeFileSync(join(dir, "token"), token);
};

/** A square with one colour, and a transparent border. */
const square = (size, text) => {
  const part = (name, data) => {
    const body = Buffer.concat([Buffer.from(name), data]);
    const [length, check] = [Buffer.alloc(4), Buffer.alloc(4)];
    length.writeUInt32BE(data.length);
    check.writeUInt32BE(crc32(body));
    return Buffer.concat([length, body, check]);
  };
  const colour = [0, 8, 16].map((bits) => 80 + ((crc32(text) >> bits) & 127));
  const rows = Buffer.concat(Array.from({ length: size }, (_, y) => Buffer.from([0, ...Array.from({ length: size }, (_, x) => [...colour, x < 4 || y < 4 || x >= size - 4 || y >= size - 4 ? 0 : 255]).flat()])));
  const head = Buffer.alloc(13);
  head.writeUInt32BE(size, 0);
  head.writeUInt32BE(size, 4);
  head.set([8, 6, 0, 0, 0], 8);
  return Buffer.concat([Buffer.from("89504e470d0a1a0a", "hex"), part("IHDR", head), part("IDAT", deflateSync(rows)), part("IEND", Buffer.alloc(0))]);
};

const api = (method, path, body, query) => {
  if (failing) return [failing, { error: "mock failure" }];
  const shown = method === "GET" && agents.find((agent) => agent.avatarVersion && path === `/v1/agents/${agent.id}/avatar`);
  if (shown) {
    const size = Number(query.get("size") ?? 256);
    if (!(size >= 32 && size <= 512)) return [400, { error: "bad size" }];
    const given = avatars[shown.id];
    return [200, given ? Buffer.from(given[size] ?? given, "base64") : square(size, shown.avatarVersion)];
  }
  const [, id, route, request] = /^\/v1\/agents\/([^/]+)\/(pending|approvals|prompts)(?:\/([^/]+)\/(?:respond|answer))?$/.exec(path) ?? [];
  // From OpenBot 0.98: an agent with access "view" gives only its place in the list.
  if (agents.some((agent) => agent.access === "view" && path.startsWith(`/v1/agents/${agent.id}/`))) return [403, { error: "view only" }];
  if (id && route === "pending" && failPending.includes(id)) return [500, { error: "mock failure" }];
  if (id && route === "pending" && method === "GET") return [200, { prompts: [], approvals: [], browserTakeovers: [], ...pending[id] }];
  if (id && request && method === "POST") {
    const list = pending[id]?.[route] ?? [];
    const place = list.findIndex((item) => String(item.requestId) === decodeURIComponent(request));
    if (place < 0) return [409, { error: "expired" }];
    if (list[place].onlyOwner) return [403, { error: "forbidden" }];
    if (route === "approvals" ? !["accept", "decline"].includes(body?.decision) : !body?.answers) return [400, { error: "bad body" }];
    list.splice(place, 1);
    return [200, { ok: true }];
  }
  if (/^\/v1\/agents\/[^/]+\/messages$/.test(path) && method === "POST") return body?.text && body.clientMessageId ? [202, { messageId: "m1", deliveries: [] }] : [400, { error: "bad body" }];
  if (method !== "GET") return [405, { error: "method not allowed" }];
  if (path !== "/v1/agents") return [404, { error: "not found" }];
  const status = old ? {} : { status: "ready", turnStartedAt: null, queuedMessages: 0 };
  return [200, agents.map((agent) => ({ ...status, routines: [], ...agent }))];
};

const control = (path, body) => {
  if (path === "/mock/requests") return [200, requests];
  if (path === "/mock/agents") agents = body;
  else if (path === "/mock/pending") pending = body;
  else if (path === "/mock/avatars") avatars = body;
  else if (path === "/mock/slow") slow = body.ms;
  else if (path === "/mock/fail-pending") failPending = body;
  else if (path === "/mock/slow-pending") slowPending = body.ms;
  else if (path === "/mock/old") old = true;
  else if (path === "/mock/restart") newToken();
  else if (path === "/mock/fail") failing = body.status;
  else return [404, {}];
  return [200, {}];
};

const server = createServer(async (request, response) => {
  let text = "";
  for await (const chunk of request) text += chunk;
  const { pathname: path, searchParams: query } = new URL(request.url, "http://127.0.0.1");
  let result;
  if (path.startsWith("/mock/")) result = control(path, text ? JSON.parse(text) : null);
  else {
    const authorized = request.headers.authorization === `Bearer ${token}`;
    requests.push({ method: request.method, path, authorized, ...(text && { body: text }) });
    if (request.method === "POST" && slow) await new Promise((done) => setTimeout(done, slow));
    if (slowPending && path.endsWith("/pending")) await new Promise((done) => setTimeout(done, slowPending));
    result = request.headers.host !== `127.0.0.1:${port}` ? [403, { error: "forbidden" }] : authorized ? api(request.method, path, text ? JSON.parse(text) : null, query) : [401, { error: "unauthorized" }];
  }
  const isPicture = Buffer.isBuffer(result[1]);
  response.writeHead(result[0], { "Content-Type": isPicture ? "image/png" : "application/json" });
  response.end(isPicture ? result[1] : JSON.stringify(result[1]));
});

server.listen(0, "127.0.0.1", () => {
  port = server.address().port;
  mkdirSync(dir, { recursive: true });
  newToken();
  writeFileSync(join(dir, "url"), `http://127.0.0.1:${port}`);
  console.log(`http://127.0.0.1:${port}`);
});
process.stdin.on("end", () => process.exit(0)).resume();

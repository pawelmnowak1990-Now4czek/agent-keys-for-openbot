#!/usr/bin/env node
// A stand-in for OpenBot's local interface, for the tests and the preview. It never connects to OpenBot.
//
//   GET /v1/agents  -> [{id, name, status, turnStartedAt, queuedMessages, routines}], as OpenBot 0.96.6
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
//   POST /mock/slow     {ms}                       -> an answer takes this long
//   POST /mock/old      {}                         -> no status fields, as OpenBot before 0.96.6
//   POST /mock/restart                             -> new token, as after a restart of OpenBot
//   POST /mock/fail     {status}                   -> all /v1 requests give this status; 0 = normal
import { randomBytes } from "node:crypto";
import { mkdirSync, writeFileSync } from "node:fs";
import { createServer } from "node:http";
import { join } from "node:path";

const dir = process.argv[2];
let token, port;
let agents = [];
let failing = 0;
let old = false;
let pending = {};
let slow = 0;
const requests = [];

const newToken = () => {
  token = `mock-${randomBytes(12).toString("hex")}`;
  writeFileSync(join(dir, "token"), token);
};

const api = (method, path, body) => {
  if (failing) return [failing, { error: "mock failure" }];
  const [, id, route, request] = /^\/v1\/agents\/([^/]+)\/(pending|approvals|prompts)(?:\/([^/]+)\/(?:respond|answer))?$/.exec(path) ?? [];
  // From OpenBot 0.98: an agent with access "view" gives only its place in the list.
  if (agents.some((agent) => agent.access === "view" && path.startsWith(`/v1/agents/${agent.id}/`))) return [403, { error: "view only" }];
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
  else if (path === "/mock/slow") slow = body.ms;
  else if (path === "/mock/old") old = true;
  else if (path === "/mock/restart") newToken();
  else if (path === "/mock/fail") failing = body.status;
  else return [404, {}];
  return [200, {}];
};

const server = createServer(async (request, response) => {
  let text = "";
  for await (const chunk of request) text += chunk;
  const path = new URL(request.url, "http://127.0.0.1").pathname;
  let result;
  if (path.startsWith("/mock/")) result = control(path, text ? JSON.parse(text) : null);
  else {
    const authorized = request.headers.authorization === `Bearer ${token}`;
    requests.push({ method: request.method, path, authorized, ...(text && { body: text }) });
    if (request.method === "POST" && slow) await new Promise((done) => setTimeout(done, slow));
    result = request.headers.host !== `127.0.0.1:${port}` ? [403, { error: "forbidden" }] : authorized ? api(request.method, path, text ? JSON.parse(text) : null) : [401, { error: "unauthorized" }];
  }
  response.writeHead(result[0], { "Content-Type": "application/json" });
  response.end(JSON.stringify(result[1]));
});

server.listen(0, "127.0.0.1", () => {
  port = server.address().port;
  mkdirSync(dir, { recursive: true });
  newToken();
  writeFileSync(join(dir, "url"), `http://127.0.0.1:${port}`);
  console.log(`http://127.0.0.1:${port}`);
});
process.stdin.on("end", () => process.exit(0)).resume();

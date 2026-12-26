#!/usr/bin/env node
// A stand-in for OpenBot's local interface, for the tests and the preview. It never connects to OpenBot.
//
//   GET /v1/agents               -> [{id, name, routines}]
//   GET /v1/agents/<id>/pending  -> {approvals, prompts, browserTakeovers}
// A wrong token gives 401, any other method 405, any other path 404. Like OpenBot, it accepts only "Host: 127.0.0.1:<port>".
//
// Usage: node tools/mock-openbot.mjs <folder>     writes the files "url" and "token" there, stops when stdin closes
// The tests control it, without a token:
//   GET  /mock/requests                            -> all /v1 requests
//   POST /mock/agents   [{id, name}]
//   POST /mock/pending  {id, pending}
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
const pending = new Map();
const requests = [];

const newToken = () => {
  token = `mock-${randomBytes(12).toString("hex")}`;
  writeFileSync(join(dir, "token"), token);
};

const api = (method, path) => {
  if (failing) return [failing, { error: "mock failure" }];
  if (method !== "GET") return [405, { error: "method not allowed" }];
  if (path === "/v1/agents") return [200, agents.map((agent) => ({ ...agent, routines: [] }))];
  const id = /^\/v1\/agents\/([^/]+)\/pending$/u.exec(path)?.[1];
  if (!id || !agents.some((agent) => agent.id === decodeURIComponent(id))) return [404, { error: "not found" }];
  return [200, { approvals: [], prompts: [], browserTakeovers: [], ...pending.get(decodeURIComponent(id)) }];
};

const control = (path, body) => {
  if (path === "/mock/requests") return [200, requests];
  if (path === "/mock/agents") agents = body;
  else if (path === "/mock/pending") pending.set(body.id, body.pending);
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
    requests.push({ method: request.method, path, authorized });
    result = request.headers.host !== `127.0.0.1:${port}` ? [403, { error: "forbidden" }] : authorized ? api(request.method, path) : [401, { error: "unauthorized" }];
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

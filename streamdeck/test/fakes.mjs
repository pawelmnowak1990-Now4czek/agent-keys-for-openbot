// Stand-ins for the Stream Deck app and for OpenBot. The tests never connect to the real ones.
import assert from "node:assert/strict";
import { execFileSync, spawn } from "node:child_process";
import { once } from "node:events";
import { chmodSync, cpSync, existsSync, mkdirSync, mkdtempSync, readFileSync, statSync, writeFileSync } from "node:fs";
import { connect } from "node:net";
import { createInterface } from "node:readline";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { WebSocketServer } from "ws";

export const id = "com.pawelnowakecommerce.agent-keys-openbot";
export const wait = (ms) => new Promise((done) => setTimeout(done, ms));
export const until = async (found, what, ms = 9000) => {
	for (const end = Date.now() + ms; Date.now() < end; await wait(30)) {
		const result = await found();
		if (result) return result;
	}
	assert.fail(`not seen: ${what}`);
};

export async function start(agents, saved = {}) {
	const temp = mkdtempSync(join(tmpdir(), "agent-keys-sd-"));
	const pictures = process.env.PICTURES ? resolve(process.env.PICTURES) : join(temp, "pictures");
	const automation = join(temp, "automation");
	const opened = join(temp, "opened.txt");
	mkdirSync(pictures, { recursive: true });
	mkdirSync(automation);
	const mock = spawn(process.execPath, ["../tools/mock-openbot.mjs", automation], { stdio: ["pipe", "pipe", "inherit"] });
	const url = String((await once(mock.stdout, "data"))[0]).trim();
	const post = (path, body = {}) => fetch(url + path, { method: "POST", body: JSON.stringify(body) });
	await post("/mock/agents", agents);
	const open = join(temp, "open");
	writeFileSync(open, `#!/bin/sh\necho "$@" >> "${opened}"\n`);
	chmodSync(open, 0o755);

	const app = new WebSocketServer({ port: 0, host: "127.0.0.1" });
	await once(app, "listening");
	const fake = { url, post, automation, port: app.address().port, messages: [], global: saved, settings: new Map(), places: new Map(), panel: undefined, plugin: undefined };
	const toPlugin = (message) => fake.plugin.send(JSON.stringify(message));
	const payload = (key) => ({ settings: fake.settings.get(key) ?? {}, controller: "Keypad", coordinates: { column: (fake.places.get(key) ?? 0) % 3, row: Math.floor((fake.places.get(key) ?? 0) / 3) }, isInMultiAction: false, resources: {} });
	const registered = new Promise((done) => {
		app.on("connection", (socket) => {
			socket.on("message", (data) => {
				const message = JSON.parse(data);
				if (message.event === "registerPlugin") {
					fake.plugin = socket;
					return done();
				}
				if (message.event === "registerPropertyInspector") return void (fake.panel = socket);
				if (socket === fake.panel) return toPlugin({ event: "sendToPlugin", action: message.action, context: fake.panelKey, payload: message.payload });
				fake.messages.push({ ...message, at: Date.now() });
				if (message.event === "getGlobalSettings") toPlugin({ event: "didReceiveGlobalSettings", id: message.id, payload: { settings: fake.global } });
				if (message.event === "setGlobalSettings") fake.global = message.payload;
				if (message.event === "setSettings") fake.settings.set(message.context, message.payload);
				if (message.event === "sendToPropertyInspector") fake.panel?.send(JSON.stringify(message));
			});
		});
	});
	const info = { application: { font: "", language: "en", platform: "mac", platformVersion: "27.3", version: "7.6.0" }, colors: {}, devicePixelRatio: 2, devices: [{ id: "d1", name: "Phone", size: { columns: 3, rows: 2 }, type: 3 }], plugin: { uuid: id, version: "0.1.0.0" } };
	// Its own copy: the SDK renames its log files at each start, and two plugins in one folder would take them from each other.
	const folder = join(temp, `${id}.sdPlugin`);
	cpSync(`${id}.sdPlugin`, folder, { recursive: true, filter: (path) => !path.endsWith("/logs") });
	// The copy for the tests, which listens to the environment, and an empty microphone app.
	cpSync("dist/plugin.js", join(folder, "bin", "plugin.js"));
	const helper = join(folder, "bin", "AgentKeysVoice.app", "Contents", "MacOS");
	mkdirSync(helper, { recursive: true });
	writeFileSync(join(helper, "AgentKeysVoice"), "");
	// As after its first start: macOS refuses every change to the helper, also to the same rights.
	chmodSync(join(helper, "AgentKeysVoice"), 0o755);
	execFileSync("/usr/bin/chflags", ["uchg", join(helper, "AgentKeysVoice")]);
	const process_ = spawn(process.execPath, ["bin/plugin.js", "-port", String(fake.port), "-pluginUUID", "p1", "-registerEvent", "registerPlugin", "-info", JSON.stringify(info)], {
		cwd: folder, env: { ...process.env, OPENBOT_AUTOMATION_DIR: automation, AGENT_KEYS_OPEN: open, AGENT_KEYS_FOLDER: temp }, stdio: "inherit",
	});
	await Promise.race([registered, once(process_, "exit").then(([code]) => assert.fail(`the plugin stopped at its start: ${code}`))]);

	return Object.assign(fake, {
		info,
		send: (event, key, action = "agent") => toPlugin({ event, action: `${id}.${action}`, context: key, device: "d1", payload: payload(key) }),
		wake: () => toPlugin({ event: "systemDidWakeUp" }),
		message: (key, body) => toPlugin({ event: "sendToPlugin", action: `${id}.agent`, context: key, payload: body }),
		images: (key) => fake.messages.filter((message) => message.event === "setImage" && (!key || message.context === key)),
		/** Where the plugin waits for the microphone app. */
		socket: async () => {
			const path = (await until(() => fake.opened().find((line) => line.includes("--socket")), "the microphone app starts")).split("--socket ")[1];
			assert.equal(statSync(path).mode & 0o777, 0o600);
			return path;
		},
		/** Stands in for the microphone app. */
		helper: async () => {
			const socket = connect(await fake.socket());
			const lines = [];
			createInterface({ input: socket }).on("line", (line) => lines.push(line));
			const say = (message) => socket.write(`${JSON.stringify(message)}\n`);
			return { socket, lines, say, line: (text) => until(() => lines.includes(text), text) };
		},
		/** The text on a key cannot be read back from its picture, so the tests compare it with a drawing of the same. */
		last: (key) => fake.images(key).at(-1)?.payload.image,
		opened: () => (existsSync(opened) ? readFileSync(opened, "utf8").trim().split("\n") : []),
		/** Waits until the plugin sends no more pictures, so a late one is not taken for the next state. */
		quiet: async () => {
			for (let count = -1; count !== fake.messages.length; await wait(800)) count = fake.messages.length;
			fake.messages = [];
		},
		requests: async () => (await fetch(url + "/mock/requests")).json(),
		/** Waits for a new picture on this key and saves it to look at. */
		picture: async (key, name) => {
			const image = await until(() => fake.images(key).at(-1), name);
			const png = Buffer.from(image.payload.image.split(",")[1], "base64");
			assert.equal(png.readUInt32BE(16), 288);
			writeFileSync(join(pictures, `${name}.png`), png);
			fake.messages = fake.messages.filter((message) => message.context !== key);
			return image.payload.image;
		},
		pictures,
		stop: () => (process_.kill(), mock.kill(), app.clients.forEach((client) => client.terminate()), app.close()),
	});
}

// Opens the settings panel in a headless browser, clicks in it, and looks at the key. Needs CHROME, the path of the browser.
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { mkdtempSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import test from "node:test";
import { pathToFileURL } from "node:url";
import { WebSocket } from "ws";
import { id, start, until, wait } from "./fakes.mjs";

test("the settings panel", { skip: !process.env.CHROME }, async (t) => {
	const deck = await start([{ id: "agent-1", name: "Ada" }, { id: "agent-2", name: "<img src=x onerror=alert(1)>" }]);
	const page = pathToFileURL(resolve(`${id}.sdPlugin/ui/agent.html`)).href;
	const chrome = spawn(process.env.CHROME, ["--remote-debugging-port=0", `--user-data-dir=${mkdtempSync(join(tmpdir(), "agent-keys-chrome-"))}`, "--window-size=420,520", "--force-device-scale-factor=2", page], { stdio: ["ignore", "ignore", "pipe"] });
	let log = "";
	chrome.stderr.on("data", (data) => (log += data));
	t.after(() => (chrome.kill(), deck.stop()));
	const port = await until(() => /ws:\/\/127\.0\.0\.1:(\d+)/.exec(log)?.[1], "browser");
	const target = await until(async () => (await (await fetch(`http://127.0.0.1:${port}/json`)).json()).find((item) => item.url === page), "page");
	const devtools = new WebSocket(target.webSocketDebuggerUrl);
	await new Promise((done) => devtools.on("open", done));
	let last = 0;
	const call = (method, params) => new Promise((done) => {
		const number = ++last;
		const listener = (data) => { const reply = JSON.parse(data); if (reply.id === number) { devtools.off("message", listener); done(reply.result); } };
		devtools.on("message", listener);
		devtools.send(JSON.stringify({ id: number, method, params }));
	});
	const run = async (expression) => {
		const { result, exceptionDetails } = await call("Runtime.evaluate", { expression, returnByValue: true });
		assert.ok(!exceptionDetails, exceptionDetails?.exception?.description);
		return result.value;
	};
	const shot = async (name) => writeFileSync(join(deck.pictures, `${name}.png`), Buffer.from((await call("Page.captureScreenshot", { format: "png" })).data, "base64"));

	deck.send("willAppear", "k1");
	await until(() => deck.settings.has("k1"), "agent");
	deck.panelKey = "k1";
	await until(() => run("typeof connectElgatoStreamDeckSocket === 'function'"), "page script");
	await run(`connectElgatoStreamDeckSocket("${deck.port}", "panel-1", "registerPropertyInspector", ${JSON.stringify(JSON.stringify(deck.info))}, ${JSON.stringify(JSON.stringify({ action: `${id}.agent`, context: "k1", device: "d1", payload: {} }))})`);
	await until(() => deck.panel, "panel connection");
	deck.send("propertyInspectorDidAppear", "k1");
	const pressed = () => run(`[...document.querySelectorAll('[aria-pressed=true]')].map((b) => b.title || b.textContent).join()`);
	await until(async () => (await pressed()) === "capsule,violet,Automatic", "first state");
	await until(() => run("[...document.images].every((image) => image.complete && image.naturalWidth === 168)"), "pictures");
	assert.equal(await run("document.querySelectorAll('#shapes button').length * 100 + document.querySelectorAll('#colours button').length"), 1008);
	await shot("panel-automatic");

	deck.messages = [];
	await run(`document.querySelector('[title=circle]').click()`);
	await until(async () => (await pressed()) === "circle,violet", "circle");
	await run(`document.querySelector('[title=red]').click()`);
	await until(async () => (await pressed()) === "circle,red", "red");
	await until(() => deck.images("k1").length === 2, "the key has the new character");
	assert.deepEqual([deck.global.agents[0].character, deck.global.agents[0].chosen], ["circle-red", true]);
	await deck.picture("k1", "chosen-character");
	await wait(100);
	await shot("panel-chosen");

	// The two options are off until the user turns them on.
	const options = () => run(`[document.getElementById("press").value, document.getElementById("talk").checked, document.getElementById("hint").textContent].join("|")`);
	assert.equal(await options(), "chat|false|");
	await run(`(() => { const s = document.getElementById("press"); s.value = "page"; s.dispatchEvent(new Event("change")); })()`);
	await until(async () => (await options()).includes('Add "Room for a page" keys'), "one key is not enough for a page");
	for (const key of ["k2", "k3"]) deck.send("willAppear", key, "room");
	await run(`document.getElementById("talk").click()`);
	await until(async () => (await options()).startsWith("page|true|The page uses all keys"), "page and voice");
	assert.deepEqual([deck.settings.get("k1").press, deck.settings.get("k1").talk, deck.settings.get("k1").agentId], ["page", true, "agent-1"]);
	await wait(100);
	await shot("panel-options");

	await run(`(() => { const s = document.getElementById("agent"); s.value = "agent-2"; s.dispatchEvent(new Event("change")); })()`);
	await until(() => deck.settings.get("k1").agentId === "agent-2", "other agent");
	await until(async () => (await pressed()) === "cloud,green,Automatic", "its character");
	assert.equal(await run("document.querySelector('#agent img, #note img') === null"), true, "a name is only text");
	await run(`document.querySelector('[title=circle]').click()`);
	await until(async () => (await pressed()) === "circle,green", "circle, green");
	await run(`document.querySelector('[title=red]').click()`);
	await until(async () => (await run("document.getElementById('note').textContent")) === "Ada has this character too.", "note");
	await run(`document.getElementById("automatic").click()`);
	await until(async () => (await pressed()) === "capsule,violet,Automatic", "automatic: the first free one, because Ada gave it back");
	await deck.post("/mock/fail", { status: 500 });
	await until(async () => (await run("document.getElementById('note').textContent")).startsWith("OpenBot does not answer"), "problem");
});

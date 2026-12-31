// The page, the answers and the voice, from the press on a key to the request at OpenBot.
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import test, { after, before } from "node:test";
import { start, until, wait } from "./fakes.mjs";

const agents = [{ id: "a", name: "Research" }, { id: "b", name: "Writer" }];
const approval = (requestId) => ({ requestId, agentId: "a", kind: "command", command: "npm install", cwd: "/Users/ada/site", reason: "The tests need it" });
const names = ["k0", "k1", "k2", "k3", "k4", "k5"];
let deck;
const sent = async () => (await deck.requests()).filter((request) => request.method === "POST").map(({ path, body }) => [path, JSON.parse(body)]);
const press = (key) => (deck.send("keyDown", key), deck.send("keyUp", key));
const show = () => names.forEach((key, i) => deck.send("willAppear", key, i < 2 ? "agent" : "room"));

before(async () => {
	deck = await start(agents);
	names.forEach((key, i) => deck.places.set(key, i));
	deck.settings.set("k0", { agentId: "a", press: "page", talk: true });
	deck.settings.set("k1", { agentId: "b" });
	show();
	await until(() => names.every((key) => deck.images(key).length > 0), "keys");
});
after(() => deck.stop());

test("page and voice", async (t) => {
	await t.test("a key without the new settings still opens the chat at once", async () => {
		deck.send("keyDown", "k1");
		await until(() => deck.opened().length === 1, "chat");
		assert.match(deck.opened()[0], /chat\/local\/b$/);
		deck.send("keyUp", "k1");
	});
	await t.test("a short press opens the page on all keys, the first key goes back", async () => {
		await deck.quiet();
		press("k0");
		await until(() => ["k0", "k1", "k2", "k3", "k4", "k5"].every((key) => deck.images(key).length > 0), "page");
		await wait(300);
		for (const [key, name] of [["k0", "page-back"], ["k1", "page-chat"], ["k2", "page-talk"], ["k3", "page-state"]]) await deck.picture(key, name);
		press("k0");
		await until(() => deck.images("k1").length > 0 && deck.images("k5").length > 0, "the agents again");
		assert.equal(deck.opened().length, 1);
	});
	await t.test("an approval: not in the first second, then once", async () => {
		await deck.post("/mock/pending", { a: { approvals: [approval("r1")] } });
		await deck.quiet();
		press("k0");
		await until(() => deck.images("k4").length > 0 && deck.images("k5").length > 0, "answers");
		press("k4");
		await wait(300);
		assert.deepEqual(await sent(), []);
		await wait(1000);
		for (const [key, name] of [["k1", "approval-text"], ["k4", "approve"], ["k5", "decline"]]) await deck.picture(key, name);
		press("k4");
		press("k4");
		press("k5");
		await until(async () => (await sent()).length > 0, "answer");
		await wait(500);
		assert.deepEqual(await sent(), [["/v1/agents/a/approvals/r1/respond", { decision: "accept" }]]);
	});
	await t.test("a question sends the label of the choice", async () => {
		await deck.post("/mock/pending", { a: { prompts: [{ requestId: "q1", questions: [{ id: "x", header: "Colour", question: "Which one ?", options: [{ label: "Red 🔴" }, { label: "Blue" }] }] }] } });
		await wait(2500);
		await deck.quiet();
		await wait(1200);
		press("k4");
		await until(async () => (await sent()).length > 1, "answer");
		assert.deepEqual((await sent())[1], ["/v1/agents/a/prompts/q1/answer", { answers: { x: ["Red 🔴"] } }]);
		press("k0");
	});

	let helper;
	const hold = async (key, id, text) => {
		deck.send("keyDown", key);
		await helper.line(`start ${id} auto`);
		helper.say({ state: "listening", id: String(id) });
		await wait(600);
		deck.send("keyUp", key);
		await helper.line("stop");
		helper.lines.length = 0;
		helper.say({ state: "working", id: String(id) });
		if (text) helper.say({ text, id: String(id) });
	};
	await t.test("hold the key of an agent: the words go to it after 3 seconds, a short press does not talk", async () => {
		await deck.quiet();
		deck.send("keyDown", "k0");
		helper = await deck.helper();
		helper.say({ state: "ready" });
		await helper.line("start 1 auto");
		helper.say({ state: "listening", id: "1" });
		await wait(600);
		await deck.picture("k0", "listening");
		deck.send("keyUp", "k0");
		await helper.line("stop");
		helper.lines.length = 0;
		helper.say({ text: "Make a commit,\nno deploy", id: "1" });
		await wait(300);
		await deck.picture("k0", "words");
		await wait(2000);
		assert.equal((await sent()).length, 2, "not yet");
		await until(async () => (await sent()).length === 3, "message", 2000);
		const [path, body] = (await sent())[2];
		assert.deepEqual([path, body.text], ["/v1/agents/a/messages", "Make a commit, no deploy"]);
		assert.match(body.clientMessageId, /^agent-keys-/);
		await wait(300);
		await deck.picture("k0", "sent");
		await wait(3300);
	});
	await t.test("a press while the words wait stops them", async () => {
		await hold("k0", 2, "Stop this");
		await wait(500);
		press("k0");
		await wait(3500);
		assert.equal((await sent()).length, 3);
	});
	await t.test("Talk on the page. Back, or another page of the deck, stops the words, also late ones", async () => {
		press("k0");
		await wait(400);
		await hold("k2", 4, "Back stops this");
		await wait(500);
		press("k0");
		await wait(3500);
		assert.equal((await sent()).length, 3);

		await hold("k0", 6, undefined);
		for (const key of names) deck.send("willDisappear", key);
		await wait(200);
		helper.say({ text: "Too late", id: "6" });
		await wait(3600);
		assert.equal((await sent()).length, 3);
		show();
		await wait(500);
	});
	await t.test("words that another page covers, or whose key gets another agent, do not go", async () => {
		deck.settings.set("k1", { agentId: "b", press: "page" });
		deck.send("didReceiveSettings", "k1");
		await hold("k0", 8, "Covered by the page of the other agent");
		await wait(300);
		press("k1");
		await wait(3600);
		assert.equal((await sent()).length, 3);
		press("k1");
		await wait(300);

		await hold("k0", 10, undefined);
		press("k1");
		await wait(200);
		helper.say({ text: "Covered while it became text", id: "10" });
		await wait(3600);
		assert.equal((await sent()).length, 3);
		press("k1");
		await wait(300);

		await hold("k0", 12, "The key now has another agent");
		await wait(300);
		deck.settings.set("k0", { agentId: "b", press: "page", talk: true });
		deck.send("didReceiveSettings", "k0");
		await wait(3600);
		assert.equal((await sent()).length, 3);
		deck.settings.set("k0", { agentId: "a", press: "page", talk: true });
		deck.send("didReceiveSettings", "k0");
		await wait(300);
	});
	await t.test("an old id, a problem, and a helper that ends", async () => {
		await deck.quiet();
		await hold("k0", 14, undefined);
		helper.say({ text: "From another recording", id: "13" });
		helper.say({ problem: "silence", id: "14" });
		await wait(400);
		await deck.picture("k0", "heard-nothing");
		helper.socket.destroy();
		await wait(6500);
		assert.equal((await sent()).length, 3);
	});
	await t.test("the real helper, when it is here", { skip: !process.env.VOICE_HELPER }, async () => {
		await deck.quiet();
		const before = deck.opened().length;
		deck.send("keyDown", "k0");
		const path = (await until(() => deck.opened().slice(before).find((line) => line.includes("--socket")), "helper")).split("--socket ")[1];
		const real = spawn(process.env.VOICE_HELPER, ["--socket", path], { stdio: "ignore" });
		// "Wait", then "Listening". How long the start takes depends on what else the Mac does.
		await until(() => deck.images("k0").length > 1, "listening", 20_000);
		await wait(800);
		deck.send("keyUp", "k0");
		await until(async () => (await sent()).length === 4, "message", 45_000);
		assert.match((await sent())[3][1].text, /pull request/i);
		real.kill();
	});
});

test("an agent that programs may only see: its page has no microphone, and a hold opens it instead of listening", async (t) => {
	const own = await start([{ id: "v", name: "Quill", access: "view", status: "needs-person" }]);
	t.after(() => own.stop());
	names.forEach((key, i) => own.places.set(key, i));
	own.settings.set("k0", { agentId: "v", press: "page", talk: true });
	names.forEach((key) => own.send("willAppear", key, key === "k0" ? "agent" : "room"));
	await until(() => names.every((key) => own.images(key).length > 0), "keys");
	await own.quiet();
	own.send("keyDown", "k0");
	await until(() => own.images("k5").length > 0 || own.images("k1").length > 0, "page");
	await wait(600);
	own.send("keyUp", "k0");
	await wait(2500);
	await own.picture("k4", "view-only");
	assert.deepEqual(own.opened(), [], "the microphone app started");
	assert.ok((await own.requests()).every((request) => request.path === "/v1/agents"), "only the list is asked for");
});

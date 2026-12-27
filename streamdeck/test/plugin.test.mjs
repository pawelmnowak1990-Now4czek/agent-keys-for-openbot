// Runs the built plugin from OpenBot to the picture and the press.
import assert from "node:assert/strict";
import test, { after, before } from "node:test";
import { start, until, wait } from "./fakes.mjs";

const list = (...agents) => agents.map(([id, name, status = "ready"]) => ({ id, name, status, ...(status === "working" && { turnStartedAt: "2026-12-27T12:00:00.000Z" }) }));
let deck;
before(async () => (deck = await start(list(["agent-1", "Ada"], ["agent-2", "Night shift for all customer questions"], ["agent-3", "🦊 Zażółć <gęślą>"], ["agent-4", "数据分析助手"]))));
after(() => deck.stop());

test("keys", async (t) => {
	await t.test("each new key takes the next agent and keeps it", async () => {
		for (const key of ["k1", "k2", "k3", "k4"]) deck.send("willAppear", key);
		deck.send("willAppear", "show", "openbot");
		await until(() => ["k1", "k2", "k3", "k4"].every((key) => deck.settings.has(key)), "agents on the keys");
		assert.deepEqual(["k1", "k2", "k3", "k4"].map((key) => deck.settings.get(key).agentId), ["agent-1", "agent-2", "agent-3", "agent-4"]);
		await wait(500);
		for (const [key, name] of [["k1", "ready"], ["k2", "long-name"], ["k3", "letters"], ["k4", "chinese"], ["show", "show"]]) await deck.picture(key, name);
		await until(() => deck.global.agents?.length === 4, "saved");
	});
	await t.test("no new pictures while nothing changes", async () => {
		await deck.quiet();
		await wait(2300);
		assert.equal(deck.images().length, 0);
	});
	await t.test("all four work: the dots move, at most 10 pictures a second", async () => {
		await deck.post("/mock/agents", list(["agent-1", "Ada", "working"], ["agent-2", "B", "working"], ["agent-3", "C", "working"], ["agent-4", "D", "working"]));
		await until(() => deck.images("k4").length > 0, "work");
		await wait(300);
		deck.messages = [];
		await wait(3000);
		const count = deck.images().length;
		assert.ok(count >= 12 && count <= 32, `${count} pictures in 3 s`);
		assert.equal(new Set(deck.images("k1").map((image) => image.payload.image)).size, 3);
		await deck.picture("k1", "working");
	});
	await t.test("the end of the work, then the states", async () => {
		await deck.post("/mock/agents", list(["agent-1", "Ada"], ["agent-2", "Research", "needs-person"], ["agent-3", "Writer", "queued"]));
		await until(() => deck.images("k4").length > 0, "no access");
		await wait(1000);
		deck.messages = deck.messages.filter((message) => message.at > Date.now() - 1100 || message.event !== "setImage");
		for (const [key, name] of [["k1", "ended"], ["k2", "your-turn"], ["k3", "queued"], ["k4", "no-access"]]) if (deck.images(key).length) await deck.picture(key, name);
	});
	await t.test("a press opens only that chat, or only OpenBot", async () => {
		deck.send("keyDown", "k2");
		await until(() => deck.opened().length === 1, "chat");
		deck.send("keyDown", "show", "openbot");
		await until(() => deck.opened().length === 2, "OpenBot");
		assert.deepEqual(deck.opened(), ["-b app.openbot.desktop openbot://chat/local/agent-2", "-b app.openbot.desktop"]);
	});
});

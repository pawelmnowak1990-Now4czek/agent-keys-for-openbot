// What the keys do when OpenBot stops, when the Mac sleeps and when no key is visible.
import assert from "node:assert/strict";
import test, { after, before } from "node:test";
import { start, until, wait } from "./fakes.mjs";

const list = (...agents) => agents.map(([id, name, status = "ready"]) => ({ id, name, status, ...(status === "working" && { turnStartedAt: "2026-12-27T12:00:00.000Z" }) }));
let deck;
before(async () => (deck = await start(list(["agent-1", "Ada"], ["agent-2", "Night shift for all customer questions"], ["agent-3", "🦊 Zażółć <gęślą>"], ["agent-4", "数据分析助手"]))));
after(() => deck.stop());

test("breaks", async (t) => {
	for (const key of ["k1", "k2", "k3", "k4"]) deck.send("willAppear", key);
	deck.send("willAppear", "show", "openbot");
	await until(() => ["k1", "k2", "k3", "k4"].every((key) => deck.settings.has(key) && deck.images(key).length > 0), "keys");
	await deck.quiet();
	await t.test("no answer, then a restart of OpenBot", async () => {
		deck.messages = [];
		await deck.post("/mock/fail", { status: 500 });
		await deck.picture("k1", "no-answer");
		await deck.picture("show", "show-no-answer");
		await deck.post("/mock/fail", { status: 0 });
		await deck.post("/mock/restart");
		await deck.picture("k1", "again");
	});
	await t.test("after sleep all keys are drawn again", async () => {
		await wait(300);
		deck.messages = [];
		deck.wake();
		await until(() => ["k1", "k2", "k3", "k4", "show"].every((key) => deck.images(key).length > 0), "all keys", 3000);
	});
	await t.test("only GET requests, fewer while no key is visible", async () => {
		for (const key of ["k1", "k2", "k3", "k4"]) deck.send("willDisappear", key);
		deck.send("willDisappear", "show", "openbot");
		await wait(300);
		const count = (await deck.requests()).length;
		await wait(5000);
		const all = await deck.requests();
		assert.ok(all.length - count <= 1, `${all.length - count} requests in 5 s`);
		assert.ok(all.every((request) => request.method === "GET" && request.path === "/v1/agents"));
	});
});

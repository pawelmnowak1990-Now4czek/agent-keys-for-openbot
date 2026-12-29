// The short press on the microphone while the words wait: it sends them at once.
import assert from "node:assert/strict";
import test, { after, before } from "node:test";
import { start, until, wait } from "./fakes.mjs";

const names = ["k0", "k1", "k2", "k3", "k4", "k5"];
let deck, helper;
const press = (key) => (deck.send("keyDown", key), deck.send("keyUp", key));
const words = async () => (await deck.requests()).filter((request) => request.method === "POST").map(({ body }) => JSON.parse(body).text);
const hold = async (key, id, text) => {
	deck.send("keyDown", key);
	await helper.line(`start ${id} auto`);
	helper.say({ state: "listening", id: String(id) });
	await wait(600);
	deck.send("keyUp", key);
	await helper.line("stop");
	helper.lines.length = 0;
	helper.say({ text, id: String(id) });
};

before(async () => {
	deck = await start([{ id: "a", name: "Research" }]);
	names.forEach((key, i) => deck.places.set(key, i));
	deck.settings.set("k0", { agentId: "a", press: "page", talk: true });
	names.forEach((key, i) => deck.send("willAppear", key, i === 0 ? "agent" : "room"));
	await until(() => names.every((key) => deck.images(key).length > 0), "keys");
});
after(() => deck.stop());

test("Send now: at once, not too early and only once. A hold records again. Clear wins", async () => {
	await deck.quiet();
	press("k0");
	await wait(400);
	deck.send("keyDown", "k2");
	helper = await deck.helper();
	helper.say({ state: "ready" });
	const start = await until(() => helper.lines.find((line) => line.startsWith("start")), "start");
	let id = Number(start.split(" ")[1]);
	helper.say({ state: "listening", id: `${id}` });
	await wait(600);
	deck.send("keyUp", "k2");
	await helper.line("stop");
	helper.lines.length = 0;
	helper.say({ text: "First", id: `${id}` });
	await wait(200);
	press("k2");
	await wait(300);
	assert.deepEqual(await words(), [], "too early");
	await wait(600);
	await deck.picture("k2", "send-now");
	press("k2");
	press("k2");
	await until(async () => (await words()).length > 0, "at once", 700);
	await wait(3300);
	assert.deepEqual(await words(), ["First"]);

	id += 1;
	await hold("k2", id, "Not this one");
	await wait(1000);
	id += 1;
	await hold("k2", id, "Second");
	await wait(1000);
	deck.send("keyDown", "k2");
	await wait(100);
	press("k5");
	await wait(600);
	deck.send("keyUp", "k2");
	assert.ok(!helper.lines.some((line) => line.startsWith("start")), "no recording after Clear");
	await wait(3000);
	assert.deepEqual(await words(), ["First"], "a hold and Clear send nothing");

	id += 2;
	await hold("k2", id, "Closed");
	await wait(1000);
	deck.send("keyDown", "k2");
	for (const key of names) deck.send("willDisappear", key);
	deck.send("keyUp", "k2");
	await wait(3300);
	assert.deepEqual(await words(), ["First"], "a page that is gone sends nothing");
});

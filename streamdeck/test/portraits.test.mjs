// The avatars from OpenBot 0.97, against the mock.
import assert from "node:assert/strict";
import test from "node:test";
import { start, until, wait } from "./fakes.mjs";

const list = (version) => [{ id: "agent-1", name: "Ada", ...(version && { avatarVersion: version }) }];
const avatarRequests = async (deck) => (await deck.requests()).filter((request) => request.path.endsWith("/avatar")).length;

test("a key shows the avatar from OpenBot, a chosen character stays, and automatic takes it back", async (t) => {
	const deck = await start(list());
	t.after(() => deck.stop());
	deck.send("willAppear", "k1");
	await until(() => deck.images("k1").length > 0, "the character");
	assert.equal(await avatarRequests(deck), 0);
	const latest = () => deck.last("k1") ?? kept;
	let kept;
	const character = await until(async () => (await wait(300), latest()), "a still key");

	await deck.post("/mock/agents", list("v1"));
	await until(() => latest() !== character, "the avatar");
	const first = latest();
	kept = await deck.picture("k1", "portrait");
	assert.equal(await avatarRequests(deck), 1);
	await wait(4500);
	assert.equal(await avatarRequests(deck), 1, "asked again without a change");

	await deck.post("/mock/agents", list("v2"));
	await until(() => latest() !== first, "the new avatar");
	const second = latest();

	deck.message("k1", { character: "circle-red" });
	await until(() => latest() !== second, "the chosen character");
	const chosen = latest();
	await deck.post("/mock/agents", list("v3"));
	await wait(4500);
	assert.equal(latest(), chosen, "the choice of the user stays");
	deck.message("k1", { character: null });
	await until(() => latest() !== chosen, "automatic");
	assert.ok(![character, first, second].includes(latest()), "the newest avatar");
});

test("an answer that is not the picture is not used and not asked for all the time", async (t) => {
	const deck = await start(list());
	t.after(() => deck.stop());
	await deck.post("/mock/avatars", { "agent-1": Buffer.from("<html>").toString("base64") });
	await deck.post("/mock/agents", list("v1"));
	deck.send("willAppear", "k1");
	await until(async () => (await avatarRequests(deck)) === 1, "the question");
	await wait(300);
	const image = deck.last("k1");
	await wait(4500);
	assert.equal(await avatarRequests(deck), 1);
	assert.equal(deck.last("k1"), image);
});

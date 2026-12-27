import assert from "node:assert/strict";
import { mkdtempSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import test from "node:test";
import { chatLink, cleanName, isLocal, isValidId, listAgents } from "../dist/openbot.js";
import { age, Team } from "../dist/team.js";

const agent = (id, status = "ready", inTurn = status === "working") => ({ id, name: id.toUpperCase(), status, inTurn });
const minute = 60_000;
const setup = (saved) => {
	const clock = { now: 1_000_000_000_000 };
	const team = new Team(() => clock.now);
	if (saved) team.load(saved);
	const see = (...agents) => ((clock.now += 2000), team.update({ agents }));
	return { clock, team, see };
};

test("the token goes only to this computer", async () => {
	for (const good of ["http://127.0.0.1:5000", "http://localhost:1", "http://[::1]:80"]) assert.ok(isLocal(good), good);
	for (const bad of ["https://127.0.0.1", "http://127.0.0.1.example.com", "http://a@127.0.0.1", "http://192.168.1.2", "file:///etc", ""]) assert.ok(!isLocal(bad), bad);
	const folder = mkdtempSync(join(tmpdir(), "agent-keys-c-"));
	process.env.OPENBOT_AUTOMATION_DIR = folder;
	assert.deepEqual(await listAgents(), { problem: "offline" });
	writeFileSync(join(folder, "token"), "t");
	writeFileSync(join(folder, "url"), "http://example.com");
	assert.deepEqual(await listAgents(), { problem: "offline" });
});

test("ids, names and links", () => {
	assert.ok(!isValidId("a/../b") && !isValidId("") && !isValidId(5) && isValidId("agent-71a1:x"));
	assert.equal(cleanName("a\u202Eb\n c", "x"), "ab c");
	assert.equal(cleanName("", "agent-0123456789"), "agent-01234567");
	assert.equal([...cleanName("x".repeat(200), "x")].length, 81);
	assert.equal(chatLink("a-1"), "openbot://chat/local/a-1");
});

test("characters: each agent has its own and keeps it", () => {
	const { team, see } = setup();
	see(agent("a"), agent("b"));
	assert.deepEqual([team.view("a").character, team.view("b").character], ["capsule-violet", "cloud-green"]);
	see(agent("c"), agent("b"), agent("a"));
	assert.deepEqual(["a", "b", "c"].map((id) => team.view(id).character), ["capsule-violet", "cloud-green", "diamond-orange"]);
	assert.ok(team.choose("a", "circle-pink") && team.chosen("a"));
	assert.ok(!team.choose("a", "../../x") && !team.choose("nobody", "circle-pink"));
	const again = setup(JSON.parse(JSON.stringify(team.save())));
	again.see(agent("a"), agent("b"), agent("c"));
	assert.deepEqual([again.team.view("a").character, again.team.chosen("a")], ["circle-pink", true]);
	again.team.choose("a", null);
	assert.deepEqual([again.team.view("a").character, again.team.chosen("a")], ["capsule-violet", false]);
});

test("81 agents: the last one has initials", () => {
	const { team, see } = setup();
	see(...Array.from({ length: 81 }, (_, i) => agent(`a${i}`)));
	assert.equal(new Set(team.list().map((item) => item.character)).size, 81);
	assert.equal(team.view("a80").character, undefined);
});

test("time: only when the plugin saw the end", () => {
	assert.deepEqual([0, 59 * minute, 61 * minute, 49 * 60 * minute].map(age), ["<1m", "59m", "1h", "2d"]);
	const { clock, team, see } = setup();
	see(agent("a"));
	assert.equal(team.view("a").age, undefined);
	see(agent("a", "working"));
	see(agent("a", "needs-person", true));
	assert.equal(team.view("a").state, "needs-person");
	see(agent("a"));
	clock.now += 12 * minute;
	assert.equal(team.view("a").age, "12m");
	see(agent("a", "working"));
	clock.now += 5 * minute; // the Mac slept
	see(agent("a"));
	assert.equal(team.view("a").age, undefined);
});

test("a new key takes the next agent", () => {
	const { team, see } = setup();
	assert.equal(team.next([]), undefined);
	see(agent("a"), agent("b"), agent("c"));
	assert.equal(team.next([]), "a");
	assert.equal(team.next(["a"]), "b");
	assert.equal(team.next([]), "c", "a and b are on another page");
	assert.equal(team.next(["b", "c"]), "a", "all had a key, but a is not on the keys now");
	assert.equal(team.next(["a", "b", "c"]), "a");
});

test("problems keep the name and the character", () => {
	const { clock, team, see } = setup();
	see(agent("a"), agent("b"));
	team.update({ problem: "offline" });
	assert.deepEqual(team.view("a"), { name: "A", character: "capsule-violet", state: "offline" });
	see(agent("b"));
	assert.equal(team.view("a").state, "no-access");
	see();
	assert.deepEqual([team.view("a").state, team.view(undefined).state], ["no-access", "no-agents"]);
	clock.now += 31 * 86_400_000;
	see(agent("b"));
	assert.equal(team.view("a").name, "OpenBot", "forgotten after 30 days");
});

test("broken saved settings do no harm", () => {
	for (const saved of [{}, null, { agents: 5 }, { agents: [null, {}, { id: "a/b" }, { id: "a", name: 5, character: "../x", seen: "?" }] }]) {
		const { team, see } = setup(saved);
		see(agent("a"));
		assert.equal(team.view("a").character, "capsule-violet");
	}
});

// What the page of an agent shows on 3 to 15 keys, and which requests may have an answer key.
import assert from "node:assert/strict";
import test from "node:test";
import { layout, nameOf } from "../dist/page.js";
import { parsePending } from "../dist/pending.js";
import { canShowAll, readable, wrap } from "../dist/text.js";

const approval = (more = {}) => ({ requestId: 7, agentId: "a", kind: "command", command: "npm install", cwd: "/Users/ada/site", reason: "Tests need it", ...more });
const question = (options, more = {}) => ({ requestId: "q1", questions: [{ id: "x", header: "Colour", question: "Which one ?", options, ...more }] });
const only = (data) => parsePending("a", data)[0];
const facts = { state: "Ready", queued: 2, routines: 3 };
const page = (count, request, more = {}) => layout({ count, facts, request, waiting: request ? 1 : 0, number: 1, justSent: false, noAnswer: false, canTalk: true, ...more });
const kinds = (cells) => cells.map((cell) => cell.kind).join(" ");
const said = (cells) => cells.filter((cell) => cell.kind === "text").flatMap((cell) => cell.lines.map((line) => line.text)).join("");

test("an agent that asks nothing", () => {
	assert.equal(kinds(page(3)), "back chat talk");
	assert.equal(kinds(page(6)), "back chat talk value value value");
	assert.equal(kinds(page(9)), "back chat talk value value value empty empty empty");
	assert.equal(kinds(page(6, undefined, { canTalk: false })), "back chat value value value empty");
});

test("an approval: all of its words, and the answers are always the last two keys", () => {
	const request = only({ approvals: [approval()] });
	assert.ok(request.canAnswer);
	for (const count of [4, 5, 6, 8, 15]) {
		const cells = page(count, request);
		assert.equal(cells.length, count);
		assert.match(kinds(cells), / yes no$/, `${count} keys`);
		for (const word of ["npm install", "/Users/ada/site", "Tests need it"]) assert.ok(said(cells).replace(/ /g, "").includes(word.replace(/ /g, "")), `${word} on ${count} keys`);
	}
	assert.equal(kinds(page(3, request)), "back text chat", "no room for the text and two answers");
	const cells = page(6, request, { outcome: "sent" });
	assert.deepEqual([cells.at(-2).label, cells.at(-2).active], ["Sent", false]);
	assert.notEqual(nameOf(page(6, request)[5]), nameOf(page(6, request, { number: 2 })[5]), "a new request is another key");
});

test("a long request has no answer key, and says where to answer", () => {
	const request = only({ approvals: [approval({ command: "rm -rf ".repeat(60) })] });
	for (const count of [3, 6, 9]) {
		const cells = page(count, request);
		assert.ok(!/yes|no\b/.test(kinds(cells)), kinds(cells));
		assert.ok(kinds(cells).includes("chat"));
	}
	assert.ok(said(page(6, request)).includes("…"));
	assert.ok(!page(6, only({ approvals: [approval({ command: "x".repeat(150) })] })).some((cell) => cell.kind === "text" && cell.lines.length > cell.size.lines));
	assert.ok(/yes no$/.test(kinds(page(15, only({ approvals: [approval({ command: "npm run build && ".repeat(6) })] })))), "more keys show more");
});

test("a question: one key for each choice", () => {
	const request = only({ prompts: [question([{ label: "Red 🔴", description: "Warm" }, { label: "Blue" }, { label: "Green" }])] });
	assert.equal(kinds(page(6, request)), "back text chat choice choice choice");
	assert.equal(request.choices[0].label, "Red 🔴");
	assert.equal(request.choices[0].shown, "Red");
	assert.equal(kinds(page(4, request)), "back text text chat", "no room for three answers");
});

test("what a key must not answer", () => {
	const cannot = {
		"an unknown field": { approvals: [approval({ sudo: true })] },
		"a cut request": { approvals: [approval({ truncated: true })] },
		"an unknown kind": { approvals: [approval({ kind: "wallet" })] },
		"nothing named": { approvals: [approval({ command: undefined })] },
		"a hidden mark": { approvals: [approval({ command: "rm \u202Etxt.exe" })] },
		"an emoji": { approvals: [approval({ command: "echo 🚀" })] },
		"unknown permissions": { approvals: [approval({ permissions: { fileSystem: { read: ["/"] }, camera: true } })] },
		"an id that changes the path": { approvals: [approval({ requestId: ".." })] },
		"two questions": { prompts: [{ requestId: "q", questions: [question([{ label: "A" }]).questions[0], question([{ label: "B" }]).questions[0]] }] },
		"more than one choice": { prompts: [question([{ label: "A" }], { multiSelect: true })] },
		"no choices": { prompts: [question([])] },
		"two choices that look the same": { prompts: [question([{ label: "Yes 🟢" }, { label: "Yes 🔴" }])] },
		"only an emoji": { prompts: [question([{ label: "👍" }])] },
		"only in OpenBot": { prompts: [{ ...question([{ label: "A" }]), requiresOpenBot: true }] },
		"the browser": { browserTakeovers: [{ requestId: "b" }] },
	};
	for (const [what, data] of Object.entries(cannot)) {
		const request = only(data);
		assert.equal(request.canAnswer, false, what);
		assert.ok(!/yes|choice/.test(kinds(page(15, request))), what);
	}
	assert.ok(only({ approvals: [approval({ truncated: false, permissions: { fileSystem: { read: ["/a"], write: null }, network: true } })] }).canAnswer);
	assert.throws(() => parsePending("a", []));
});

test("the spoken words, and the key that stops them", () => {
	const voice = { state: "text", agentId: "a", text: "Make a commit and push, but do not deploy yet", problem: "", percent: 0, seconds: 3 };
	const cells = page(6, undefined, { voice });
	assert.equal(kinds(cells), "back text empty empty empty clear");
	assert.equal(cells.at(-1).label, "Clear? 3");
	assert.equal(kinds(page(3, undefined, { voice })), "back text clear");
	assert.ok(!kinds(page(6, undefined, { voice: { ...voice, state: "sending" } })).includes("clear"));
	assert.ok(said(page(3, undefined, { voice: { ...voice, text: "word ".repeat(80) } })).endsWith("…"));
});

test("Send now is where Talk was, and the words and Clear stay", () => {
	const voice = { state: "text", agentId: "a", text: "Make a commit", problem: "", percent: 0, seconds: 3, canSend: false };
	const at = page(6).findIndex((cell) => cell.kind === "talk");
	assert.equal(at, 2);
	const early = page(6, undefined, { voice, talkAt: at });
	assert.equal(kinds(early), "back text talk empty empty clear");
	assert.deepEqual([early[2].label, early[2].send], ["Talk", false]);
	const later = page(6, undefined, { voice: { ...voice, canSend: true, seconds: 2 }, talkAt: at });
	assert.deepEqual([later[2].label, later[2].send, later.at(-1).label], ["Send now", true, "Clear? 2"]);
	assert.equal(kinds(page(5, undefined, { voice, talkAt: 4 })), "back text empty clear talk");
	assert.equal(kinds(page(6, undefined, { voice: { ...voice, text: "word ".repeat(80) }, talkAt: 2 })), "back text talk text text clear");
	assert.equal(kinds(page(4, undefined, { voice, talkAt: 2 })), "back text empty clear", "too few keys");
	for (const state of ["sending", "sent", "problem"]) assert.ok(!kinds(page(6, undefined, { voice: { ...voice, state }, talkAt: 2 })).includes("talk"), state);
	for (const talkAt of [0, 6, -1]) assert.equal(page(6, undefined, { voice, talkAt }).length, 6);
});

test("text", () => {
	assert.equal(wrap("a".repeat(100), 6.2).join(""), "a".repeat(100));
	assert.equal(wrap("one two three", 4).join(" "), "one two three");
	assert.equal(readable("a\u202Eb  🚀 c\n🚀\nd"), "ab c\nd");
	assert.ok(canShowAll("Zażółć\n\t数据"));
	assert.ok(!canShowAll("שלום"));
});

// The page of one agent. It has no place of its own: for a moment it takes the keys of this plugin that are already on the deck.
// So it works on each device and with each number of keys, and needs no second profile.
import type { Outcome } from "./openbot.js";
import type { Request } from "./pending.js";
import { wrap } from "./text.js";
import type { VoiceView } from "./voice.js";

/** font and step in parts of the key, width in units of the font. */
export type Size = { font: number; step: number; width: number; lines: number; choice: number };
export const large: Size = { font: 0.147, step: 0.172, width: 6.2, lines: 5, choice: 4 };
export const medium: Size = { font: 0.121, step: 0.138, width: 7.5, lines: 7, choice: 5 };
const sizes = [large, medium];

export type Line = { text: string; dim?: boolean };
/** number: of the request, so an old key does not answer a new request. */
export type Cell =
	| { kind: "back" | "empty" }
	| { kind: "chat" | "clear"; label: string }
	/** send: the words wait, and a short press sends them. */
	| { kind: "talk"; label: string; active: boolean; send?: boolean }
	| { kind: "value"; label: string; value: string }
	| { kind: "text"; lines: Line[]; size: Size }
	| { kind: "yes" | "no"; label: string; active: boolean; number: number }
	| { kind: "choice"; label: string; active: boolean; number: number; index: number; lines: Line[]; size: Size };

export type Facts = { state: string; works?: string; ended?: string; queued: number; routines: number };

/** With fewer keys a page has no room for an answer. */
export const fewest = 3;
/** More text than this is not nice to read on keys. */
const mostText = 5;

const problems: Record<string, string> = {
	microphone: "Allow the microphone in the Mac settings",
	"no-microphone": "No microphone. Connect one or choose it in Sound",
	download: "Could not download the speech model. Try again",
	late: "Microphone was slow. Talk when you see Listening",
	"no-start": "The microphone did not start. Try again",
	mute: "The microphone is silent. Check it in Sound",
	silence: "I heard nothing",
	early: "Hold the key and talk",
	access: "Not sent. Set Local scripts of this agent to Full",
	limit: "Not sent. Too many messages in this hour",
	unclear: "I do not know if it was sent. Look in the chat",
};
export const problemText = (problem: string) => problems[problem] ?? "Voice does not work";

export function talkLabel(voice?: VoiceView): string {
	switch (voice?.state) {
		case "starting": case "working": case "sending": return "Wait";
		case "asking": return "See Mac";
		case "downloading": return `Loading ${voice.percent}%`;
		case "listening": return "Listening";
		case "sent": return "Sent";
		case "text": return voice.canSend ? "Send now" : "Talk";
		default: return "Talk";
	}
}

const outcomes: Record<Outcome | "sending", string> = { sending: "Sending", sent: "Sent", expired: "Expired", access: "Use chat", limit: "Check chat", unclear: "Check chat" };

const lines = (text: string, size: Size): Line[] => wrap(text, size.width).map((line) => ({ text: line }));

/** The words of a request. A title is never alone at the end of a key. */
function words(request: Request, waiting: number, size: Size): Line[] {
	const result: Line[] = [];
	request.details.forEach(({ title, text }, i) => {
		if (result.length % size.lines === size.lines - 1) result.push({ text: "" });
		result.push({ text: i === 0 && waiting > 1 ? `${title} (1 of ${waiting})` : title, dim: true }, ...lines(text, size));
	});
	return result;
}

const choiceLines = ({ shown, description }: Request["choices"][number], size: Size): Line[] => [...lines(shown, size), ...(description ? lines(description, size).map((line) => ({ ...line, dim: true })) : [])];

function textCells(all: Line[], size: Size, most: number): Cell[] {
	const shown = all.length > most * size.lines ? [...all.slice(0, most * size.lines - 1), { text: "…" }] : all;
	return Array.from({ length: Math.ceil(shown.length / size.lines) }, (_, i) => ({ kind: "text", lines: shown.slice(i * size.lines, (i + 1) * size.lines), size }));
}

/** The answer keys and the text, or null when there is no room for all of it. */
function answerable(request: Request, waiting: number, room: number, number: number, outcome?: Outcome | "sending"): [text: Cell[], answers: Cell[]] | null {
	const count = request.kind === "approval" ? 2 : request.choices.length;
	const most = Math.min(mostText, room - count);
	if (!request.canAnswer || most < 1) return null;
	const size = sizes.find((size) => words(request, waiting, size).length <= most * size.lines);
	const choiceSize = sizes.find((size) => request.choices.every((choice) => choiceLines(choice, size).length <= size.choice));
	if (!size || !choiceSize) return null;
	const active = outcome === undefined;
	const label = (text: string) => (outcome === undefined ? text : outcomes[outcome]);
	const answers: Cell[] =
		request.kind === "approval"
			? [{ kind: "yes", label: label("Approve"), active, number }, { kind: "no", label: "Decline", active, number }]
			: request.choices.map((choice, index) => ({ kind: "choice", label: label(`Answer ${index + 1}`), active, number, index, lines: choiceLines(choice, choiceSize), size: choiceSize }));
	return [textCells(words(request, waiting, size), size, most), answers];
}

export type Shown = { count: number; facts: Facts; request?: Request; waiting: number; number: number; outcome?: Outcome | "sending"; justSent: boolean; noAnswer: boolean; voice?: VoiceView; canTalk: boolean; /** The place of the "Talk" key that the user held. */ talkAt?: number; viewOnly?: boolean };

/** What each key shows, in the order of the keys. The first one goes back, the answers are the last ones. */
export function layout({ count, facts, request, waiting, number, outcome, justSent, noAnswer, voice, canTalk, talkAt, viewOnly }: Shown): Cell[] {
	const room = count - 1;
	const chat: Cell = { kind: "chat", label: "Open chat" };
	const talk: Cell[] = canTalk ? [{ kind: "talk", label: talkLabel(voice), active: voice?.state === "listening" }] : [];
	const note = (text: string): Cell => ({ kind: "text", lines: lines(text, large), size: large });
	const fill = (start: Cell[], end: Cell[] = []): Cell[] => {
		const first = start.slice(0, room - end.length);
		return [{ kind: "back" }, ...first, ...Array.from({ length: room - first.length - end.length }, (): Cell => ({ kind: "empty" })), ...end];
	};

	if (voice && ["text", "sending", "sent", "problem"].includes(voice.state)) {
		const text = voice.state === "problem" ? problemText(voice.problem) : voice.state === "sent" ? "Sent" : voice.text;
		const end: Cell[] = voice.state === "text" ? [{ kind: "clear", label: `Clear? ${voice.seconds}` }] : [];
		// The microphone stays under the finger. On fewer keys the words need its place.
		const send = voice.state === "text" && talkAt !== undefined && talkAt > 0 && talkAt < count && count >= 5;
		const most = Math.min(mostText, room - 1 - (send ? 1 : 0));
		const size = sizes.find((size) => lines(text, size).length <= most * size.lines) ?? medium;
		const words = textCells(lines(text, size), size, most);
		if (!send) return fill(words, end);
		const others = [...words, ...Array.from({ length: room - 1 - words.length - end.length }, (): Cell => ({ kind: "empty" })), ...end];
		others.splice(talkAt - 1, 0, { kind: "talk", label: talkLabel(voice), active: false, send: voice.canSend });
		return [{ kind: "back" }, ...others];
	}
	// While the user talks, the key that they hold stays where it is.
	if (request) {
		const found = answerable(request, waiting, room, number, outcome);
		if (found) return fill([...found[0], ...(room > found[0].length + found[1].length ? [chat] : []), ...(room > found[0].length + found[1].length + 1 ? talk : [])], found[1]);
		const what = request.kind === "browser" ? "The agent needs you in its browser. Press Open chat" : "Press Open chat to read all and answer";
		const all = words(request, waiting, medium);
		const texts = all.length > 0 && room > 2 ? textCells(all, medium, Math.min(3, room - 2)) : [];
		return fill([...texts, note(what), chat, ...talk]);
	}
	if (justSent || noAnswer) return fill([note(justSent ? "Sent" : "No answer from OpenBot"), chat, ...talk]);
	return fill([
		chat,
		...talk,
		{ kind: "value", label: facts.works ? "Works" : facts.ended ? "Ended" : "State", value: facts.works ?? facts.ended ?? facts.state },
		{ kind: "value", label: "In queue", value: String(facts.queued) },
		viewOnly ? note("View only. Answer in OpenBot") : { kind: "value", label: "Routines", value: String(facts.routines) },
	]);
}

/** Two cells with the same name do the same. After a change of the name, a key takes no press for a moment. */
export const nameOf = (cell: Cell) => [cell.kind, "number" in cell ? cell.number : "", "index" in cell ? cell.index : ""].join("|");

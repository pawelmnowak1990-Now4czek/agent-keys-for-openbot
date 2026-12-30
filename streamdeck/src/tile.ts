// Draws one key: the character, the name and the state band. The same look as Agent Keys for the MX Creative Keypad.
import { initWasm, Resvg } from "@resvg/resvg-wasm";
import { existsSync, readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { large, medium, problemText, talkLabel, type Cell, type Line, type Size } from "./page.js";
import type { TeamProblem, View } from "./team.js";
import { pictureOf } from "./portraits.js";
import { wrap } from "./text.js";
import type { VoiceView } from "./voice.js";

/** id: gives the colour of the initials, when there is no character. */
export type Tile = View & { id?: string; phase?: number };

const plugin = join(dirname(fileURLToPath(import.meta.url)), "..");
const fonts = ["/System/Library/Fonts/HelveticaNeue.ttc", "/System/Library/Fonts/Avenir Next.ttc"];
const ready = initWasm(readFileSync(join(plugin, "bin", "resvg.wasm")));
const fontBuffers = fonts.filter((file) => existsSync(file)).map((file) => new Uint8Array(readFileSync(file)));

const grey = "#58606e";
const looks: Record<Tile["state"], [text: string, band: string, ink?: string]> = {
	ready: ["Ready", "#2c2c2c"],
	queued: ["Queued", grey],
	working: ["", "#1862d6"],
	"needs-person": ["Your turn", "#f5a623", "#111"],
	unknown: ["No data", grey],
	offline: ["Offline", grey],
	"no-answer": ["No answer", "#c41e2a"],
	"old-openbot": ["Update app", grey],
	"no-agents": ["No agents", grey],
	"no-access": ["No access", grey],
	checking: ["Checking", grey],
};

export const stateText = (state: Tile["state"]) => looks[state][0] || "Working";

const pictures = new Map<string, string>();
function drawCharacter(character: string): string {
	let data = pictures.get(character);
	if (!data) {
		data = readFileSync(join(plugin, "imgs", "avatars", `${character}.png`)).toString("base64");
		pictures.set(character, data);
	}
	return `<image x="60" y="0" width="168" height="168" href="data:image/png;base64,${data}"/>`;
}

/** The avatar from OpenBot, else the character, else initials. */
function face({ portrait, character, name, id = "" }: Tile): string {
	const data = portrait && pictureOf(portrait);
	if (data) return `<image x="60" y="0" width="168" height="168" href="data:image/png;base64,${data}"/>`;
	return character ? drawCharacter(character) : id ? initials(name, id) : "";
}

const escape = (text: string) => text.replace(/[<>&"']/g, (letter) => `&#${letter.charCodeAt(0)};`);
const options = { font: { fontBuffers, defaultFontFamily: "Helvetica Neue" } };
const isEmoji = (letter: string) => /\p{Extended_Pictographic}|\p{Regional_Indicator}|\uFE0F|\u20E3/u.test(letter);

/** Helvetica Neue has no Chinese, Japanese, Korean, Arabic or Hebrew. That font is large, so only a name that needs it loads it. */
let hasAllLetters = false;
function loadLettersFor(name: string): void {
	if (hasAllLetters || !/[^\p{Script=Latin}\p{Script=Cyrillic}\p{Script=Greek}\p{Script=Common}\p{Script=Inherited}]/u.test(name)) return;
	hasAllLetters = true;
	const file = "/System/Library/Fonts/Supplemental/Arial Unicode.ttf";
	if (existsSync(file)) fontBuffers.push(new Uint8Array(readFileSync(file)));
}

const circles = ["#be363c", "#b05214", "#8c6208", "#587414", "#1c7e3e", "#0a7a70", "#0c7296", "#2c64c8", "#5c54d0", "#8646c4", "#aa38a0", "#ba326c"];
/** For the agents after the last character. */
function initials(name: string, id: string): string {
	const words = name.split(/[\s\-_./()]+/).map((word) => [...word].filter((letter) => /[\p{L}\p{N}]/u.test(letter))).filter((word) => word.length > 0);
	const text = (words.length > 1 ? words[0]![0]! + words[1]![0]! : (words[0]?.slice(0, 2).join("") ?? "?")).toUpperCase();
	const place = [...id].reduce((sum, letter) => (sum * 31 + letter.charCodeAt(0)) >>> 0, 7) % circles.length;
	return `<circle cx="144" cy="84" r="72" fill="${circles[place]}"/><text x="144" y="107" font-size="64" fill="#fff" text-anchor="middle">${escape(text)}</text>`;
}

function width(text: string, size: number): number {
	const drawn = new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="4000" height="100"><text x="0" y="60" font-size="${size}">${escape(text)}</text></svg>`, options);
	const box = drawn.getBBox();
	const result = box ? box.x + box.width : 0;
	box?.free();
	drawn.free();
	return result;
}

const lines = new Map<string, string>();
/** The name in one line: a long one gets smaller letters, then "…". Emoji are left out, because the fonts here do not have them. */
function nameLine(name: string): string {
	let line = lines.get(name);
	if (line === undefined) {
		const letters = [...new Intl.Segmenter().segment(name)].map((part) => part.segment).filter((letter) => !isEmoji(letter));
		let text = letters.join("").replace(/\s+/g, " ").trim() || "Agent";
		let size = Math.min(40, Math.floor((40 * 268) / Math.max(width(text, 40), 1)));
		if (size < 28) {
			size = 28;
			while (letters.length > 1 && width(text, size) > 268) {
				letters.pop();
				text = letters.join("").trim() + "…";
			}
		}
		line = `<text x="144" y="200" font-size="${size}" fill="#fff" text-anchor="middle">${escape(text)}</text>`;
		if (lines.size > 200) lines.clear();
		lines.set(name, line);
	}
	return line;
}

/** Three dots: each one grows and gets brighter when its turn comes. */
function dots(phase: number): string {
	return [0, 1, 2]
		.map((i) => {
			const wave = Math.max(0, Math.cos(2 * Math.PI * (phase - i / 3)));
			const shade = Math.round(150 + 105 * wave);
			return `<circle cx="${144 + (i - 1) * 42}" cy="253" r="${(10 + 8 * wave).toFixed(1)}" fill="rgb(${shade},${shade},255)"/>`;
		})
		.join("");
}

const band = (text: string, colour: string, ink = "#fff") =>
	`<rect y="219" width="288" height="69" fill="${colour}"/><text x="144" y="267" font-family="Avenir Next" font-weight="700" font-size="38" fill="${ink}" text-anchor="middle">${escape(text)}</text>`;

/** One agent. */
export async function drawAgent(tile: Tile, back = false): Promise<string> {
	const { name, state, age, phase = 0 } = tile;
	await ready;
	loadLettersFor(name);
	const [text, colour, ink] = looks[state];
	return render(face(tile) + nameLine(name) + (back ? band("Back", "#2c2c2c") : band(age ?? text, colour, ink) + (state === "working" ? dots(phase) : "")));
}

const symbols: Record<string, string> = {
	chat: "M102 156L186 71M129 71H186V129",
	yes: "M91 122L129 159L202 73",
	no: "M103 73L185 154M185 73L103 154",
	clear: "M103 73L185 154M185 73L103 154",
	talk: "M119 78a25 25 0 0 1 50 0v32a25 25 0 0 1-50 0zM92 108a52 52 0 0 0 104 0M144 160v26",
};
const symbol = (name: string, active = true) => `<path d="${symbols[name]}" fill="none" stroke="${active ? "#fff" : "#8a8a8a"}" stroke-width="14" stroke-linecap="round" stroke-linejoin="round"/>`;

/** Lines in the middle of this height. */
function block(lines: Line[], size: Size, height: number): string {
	const step = size.step * 288;
	const top = (height - lines.length * step) / 2;
	return lines
		.map(({ text, dim }, i) => `<text x="144" y="${(top + step * (i + 0.76)).toFixed(1)}" font-size="${(size.font * 288).toFixed(1)}" font-weight="500" fill="${dim ? "#afafaf" : "#fff"}" text-anchor="middle">${escape(text)}</text>`)
		.join("");
}

/** One key of the page of an agent. */
export async function drawCell(cell: Exclude<Cell, { kind: "back" }>): Promise<string> {
	if ("lines" in cell) loadLettersFor(cell.lines.map((line) => line.text).join(""));
	switch (cell.kind) {
		case "text": return render(block(cell.lines, cell.size, 288));
		case "value": return render(`<text x="144" y="138" font-size="80" fill="#fff" text-anchor="middle">${escape(cell.value)}</text>` + band(cell.label, "#2c2c2c"));
		case "choice": return render(block(cell.lines, cell.size, 219) + band(cell.label, cell.active ? "#1862d6" : grey));
		case "chat": return render(symbol("chat") + band(cell.label, "#2c2c2c"));
		case "clear": return render(symbol("clear") + band(cell.label, "#c41e2a"));
		case "talk": return render(symbol("talk") + band(cell.label, cell.active ? "#c41e2a" : cell.send ? "#18783e" : "#2c2c2c"));
		case "yes": return render(symbol("yes", cell.active) + band(cell.label, cell.active ? "#18783e" : grey));
		case "no": return render(symbol("no", cell.active) + band(cell.label, cell.active ? "#c41e2a" : grey));
		default: return render("");
	}
}

/** The key of an agent while the user talks to it: what goes on, and then the words, or their start. */
export async function drawSpoken(tile: Tile, voice: VoiceView): Promise<string> {
	await ready;
	loadLettersFor(tile.name + voice.text);
	if (voice.state !== "text" && voice.state !== "problem") {
		const colour = voice.state === "listening" ? "#c41e2a" : voice.state === "sent" ? "#18783e" : grey;
		return render(face(tile) + nameLine(tile.name) + band(talkLabel(voice), colour));
	}
	const words = voice.state === "text" ? voice.text : problemText(voice.problem);
	const size = wrap(words, large.width).length <= large.choice ? large : medium;
	const all = wrap(words, size.width).map((text) => ({ text }));
	const shown = all.length > size.choice ? [...all.slice(0, size.choice - 1), { text: "…" }] : all;
	return render(block(shown, size, 219) + (voice.state === "text" ? band(`Clear? ${voice.seconds}`, "#c41e2a") : band("Not sent", grey)));
}

/** The "Show OpenBot" key. The band shows only a problem. */
export async function drawShow(problem?: TeamProblem): Promise<string> {
	const [text, colour, ink] = looks[problem ?? "ready"];
	const middle = problem ? 0 : 34;
	return render(["Show", "OpenBot"].map((word, i) => `<text x="144" y="${100 + middle + i * 62}" font-size="54" fill="#fff" text-anchor="middle">${word}</text>`).join("") + (problem ? band(text, colour, ink) : ""));
}

/** A PNG of 288 x 288 pixels as a data URL. Stream Deck makes it smaller for each device. */
async function render(content: string): Promise<string> {
	await ready;
	const drawing = new Resvg(`<svg xmlns="http://www.w3.org/2000/svg" width="288" height="288"><rect width="288" height="288"/>${content}</svg>`, options);
	const image = drawing.render();
	const png = Buffer.from(image.asPng()).toString("base64");
	image.free();
	drawing.free();
	return `data:image/png;base64,${png}`;
}

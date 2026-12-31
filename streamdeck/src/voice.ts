// Hold a key and talk to one agent. The small app AgentKeysVoice listens and makes the text, on this Mac.
import { execFile } from "node:child_process";
import { randomBytes } from "node:crypto";
import { accessSync, chmodSync, constants, existsSync, mkdirSync, rmSync } from "node:fs";
import { createServer, type Server, type Socket } from "node:net";
import { homedir, release } from "node:os";
import { join } from "node:path";
import { createInterface } from "node:readline";
import type { Outcome } from "./openbot.js";
import { readable } from "./text.js";

export type VoiceState = "off" | "starting" | "asking" | "downloading" | "listening" | "working" | "text" | "sending" | "sent" | "problem";
export type VoiceView = { state: VoiceState; agentId?: string; text: string; problem: string; percent: number; seconds: number; canSend: boolean };

const readFor = 3000;
/**
 * A short press does not send in this time after the words show. A second tap after the release, or a tap on "Wait", can come just
 * when they show. A person needs about half a second to see new words and to stop a finger that already moves.
 */
const sendAfter = 800;
const shortest = 400;
/** A Bluetooth microphone can need some seconds to start. A recording shorter than this has no words of the user. */
const shortestWords = 600;
/** macOS prepares the speech model at its first use, which can take half a minute. Later it is a moment. */
const longestWork = 45_000;
const showSent = 3000;
const idleFor = 600_000;
const off: VoiceView = { state: "off", text: "", problem: "", percent: 0, seconds: 0, canSend: false };

export type VoiceOptions = {
	helper: string;
	send: (agentId: string, text: string) => Promise<Outcome>;
	changed: () => void;
	/** False when the keys with the words are gone: then the user cannot stop them any more, so they do not go. */
	isShown: (place: string) => boolean;
	log: (text: string) => void;
};

/** In decibels. Also a quiet room is louder than this, so the microphone is muted or gives nothing. */
const noSound = -70;

/** For the log: how loud the recording was, and the kind of the microphone. Not the words and not a name. */
const soundOf = ({ loudest, microphone }: { loudest?: unknown; microphone?: unknown }) =>
	(/^-?\d{1,3}$/.test(String(loudest)) ? `, loudest ${loudest} dB` : "") + (/^[a-z-]{1,12}$/.test(String(microphone ?? "")) ? `, ${microphone}` : "");

/** After the helper ran once, macOS can refuse every change to it, also to the same rights. So a helper that is a program already is left alone. */
function makeProgram(path: string): void {
	try {
		accessSync(path, constants.X_OK);
	} catch {
		chmodSync(path, 0o755);
	}
}

export class Voice {
	view = off;
	place = "";
	readonly #options: VoiceOptions;
	#server?: Server;
	#socket?: Socket;
	#ready = false;
	#down = false;
	/** The microphone key is down again while the words wait: until it is clear if this is a short press or a hold. */
	#paused = false;
	#pressed = 0;
	/** When the microphone started, and for how long the user could talk before the release. */
	#heardFrom?: number;
	#heardFor = 0;
	#since = 0;
	/** Each recording has its own number, so a late text cannot go to the agent of the next one. */
	#number = 0;
	#timer?: NodeJS.Timeout;
	#idle?: NodeJS.Timeout;

	constructor(options: VoiceOptions) {
		this.#options = options;
	}

	/** macOS 26 is Darwin 25. */
	get isPossible(): boolean {
		return process.arch === "arm64" && Number(release().split(".")[0]) >= 25 && existsSync(this.#options.helper);
	}

	of = (agentId?: string): VoiceView | undefined => (agentId && this.view.agentId === agentId && this.view.state !== "off" ? this.view : undefined);

	press(agentId: string, place: string): void {
		if (["working", "asking", "downloading", "sending"].includes(this.view.state) || this.#down) return;
		this.#down = true;
		this.#pressed = Date.now();
		this.#heardFrom = undefined;
		this.#heardFor = 0;
		this.#number++;
		this.place = place;
		this.#set({ ...off, state: "starting", agentId });
		this.#timer ??= setInterval(() => this.#tick(), 100);
		if (this.#ready) this.#tell(`start ${this.#number} auto`);
		else if (!this.#server) this.#start();
	}

	release(): void {
		if (!this.#down) return;
		this.#down = false;
		this.#heardFor = Date.now() - (this.#heardFrom ?? Date.now());
		if (this.view.state !== "listening" && this.view.state !== "starting") return; // macOS asks, or the model comes.
		if (Date.now() - this.#pressed < shortest) {
			this.#tell("cancel");
			this.#set({ ...this.view, state: "problem", problem: "early" });
		} else if (this.#ready) {
			this.#tell("stop");
			this.#set({ ...this.view, state: "working" });
		}
	}

	/** The microphone key goes down while the words wait. False when it is another moment. */
	pause(): boolean {
		return this.view.state === "text" && (this.#paused = true);
	}

	/** The key is no longer part of this: the 3 seconds go on. */
	resume(): void {
		this.#paused = false;
	}

	/** It was a short press: the words go now, not after 3 seconds. */
	sendNow(): void {
		if (!this.#paused) return;
		this.#paused = false;
		if (this.view.state === "text" && this.view.canSend) this.#go();
	}

	/** Forgets the words, and stops a recording. A message that is on its way cannot come back, so its result still shows. */
	clear(): void {
		if (!this.#down && this.view.state === "off") return;
		if (this.#down || ["listening", "working", "starting"].includes(this.view.state)) this.#tell("cancel");
		this.#down = false;
		this.#number++;
		if (this.view.state !== "sending") this.#set(off);
	}

	/** Ends the helper: it stops when its connection closes. */
	stop(): void {
		clearTimeout(this.#idle);
		this.#socket?.destroy();
		this.#server?.close();
		this.#socket = this.#server = undefined;
		this.#ready = this.#down = false;
	}

	#set(view: VoiceView): void {
		if (view.state !== this.view.state) {
			this.#since = Date.now();
			this.#paused = false;
		}
		this.view = view;
		this.#options.changed();
	}

	#tell(line: string): void {
		this.#socket?.write(`${line}\n`);
	}

	#fail(problem: string): void {
		this.stop();
		if (["starting", "asking", "downloading", "listening", "working"].includes(this.view.state)) this.#set({ ...this.view, state: "problem", problem });
	}

	#tick(): void {
		const waited = Date.now() - this.#since;
		const { state } = this.view;
		if (state === "text" && this.#paused) return;
		if (state === "working" && waited > longestWork) this.#fail("speech");
		else if (state === "starting" && waited > (this.#down ? longestWork : 10_000)) this.#fail("helper");
		else if (state === "text" && waited >= readFor) this.#go();
		else if (state === "text") {
			const seconds = Math.ceil((readFor - waited) / 1000);
			const canSend = waited >= sendAfter;
			if (seconds !== this.view.seconds || canSend !== this.view.canSend) this.#set({ ...this.view, seconds, canSend });
		} else if (state === "sent" && waited > showSent) this.#set(off);
		else if (state === "problem" && waited > 2 * showSent) this.#set(off);
		else if (state === "off" && !this.#down) {
			clearInterval(this.#timer);
			this.#timer = undefined;
		}
	}

	/** The state changes at once, so the words go only one time. */
	#go(): void {
		if (!this.#options.isShown(this.place)) {
			this.#options.log("Spoken message: not sent, the keys do not show it any more.");
			return this.#set(off);
		}
		const { agentId, text } = this.view;
		this.#set({ ...this.view, state: "sending" });
		void this.#options.send(agentId!, text).then((outcome) => {
			this.#options.log(`Spoken message: ${outcome}.`);
			if (this.view.state === "sending") this.#set({ ...this.view, state: outcome === "sent" ? "sent" : "problem", problem: outcome === "sent" ? "" : outcome });
		});
	}

	/** Only this user can reach the socket. The helper itself checks who is on the other side. */
	#start(): void {
		const folder = (TESTING && process.env.AGENT_KEYS_FOLDER) || join(homedir(), "Library", "Application Support", "AgentKeys");
		const path = join(folder, `voice-${randomBytes(4).toString("hex")}.sock`);
		try {
			mkdirSync(folder, { recursive: true });
			makeProgram(join(this.#options.helper, "Contents", "MacOS", "AgentKeysVoice"));
		} catch {
			return this.#fail("helper");
		}
		const server = createServer((socket) => {
			if (this.#socket || this.#server !== server) return void socket.destroy();
			this.#socket = socket;
			rmSync(path, { force: true });
			socket.on("error", () => {});
			socket.on("close", () => this.#socket === socket && this.#fail("helper"));
			createInterface({ input: socket }).on("line", (line) => this.#socket === socket && this.#take(line));
			this.#stayAwake();
		});
		this.#server = server;
		server.on("error", () => this.#fail("helper"));
		// Between listen and chmod nobody else can connect: the umask of this process makes the file private from its start.
		const before = process.umask(0o177);
		server.listen(path, () => {
			execFile((TESTING && process.env.AGENT_KEYS_OPEN) || "/usr/bin/open", ["-g", "-n", "-a", this.#options.helper, "--args", "--socket", path], (error) => error && this.#fail("helper"));
		});
		process.umask(before);
		setTimeout(() => this.#server === server && !this.#ready && this.#fail("helper"), 10_000);
	}

	/** The helper ends some minutes after the last use. */
	#stayAwake(): void {
		clearTimeout(this.#idle);
		this.#idle = setTimeout(() => (this.view.state === "off" ? this.stop() : this.#stayAwake()), idleFor);
	}

	#take(line: string): void {
		let message: { state?: string; text?: string; problem?: string; percent?: string; id?: string; loudest?: string; microphone?: string };
		try {
			message = JSON.parse(line);
		} catch {
			return;
		}
		if (typeof message !== "object" || message === null || (this.#ready && message.id !== String(this.#number))) return;
		this.#stayAwake();
		const { state, text, problem } = message;
		if (state !== "downloading" || this.view.state !== "downloading") this.#options.log(`Voice: ${state ?? (typeof text === "string" ? "text" : problem)}${soundOf(message)}.`);
		if (state === "ready" && !this.#ready) {
			this.#ready = true;
			if (this.#down) this.#tell(`start ${this.#number} auto`);
			else if (this.view.state === "starting") this.#set({ ...this.view, state: "problem", problem: "early" });
		} else if (state === "ready" && ["asking", "downloading"].includes(this.view.state)) {
			this.#down = false;
			this.#set(off);
		} else if (state === "asking") this.#set({ ...this.view, state });
		else if (state === "downloading") this.#set({ ...this.view, state, percent: Number(message.percent) || 0 });
		else if (state === "listening" && this.#down) {
			this.#heardFrom = Date.now();
			this.#set({ ...this.view, state });
		}
		else if (state === "working" && this.view.state === "listening") {
			this.#down = false; // The longest recording is over.
			this.#heardFor = Date.now() - (this.#heardFrom ?? Date.now());
			this.#set({ ...this.view, state });
		} else if (typeof text === "string" && this.view.state === "working") {
			const words = readable(text).replace(/\n/g, " ");
			this.#set(words ? { ...this.view, state: "text", text: words, seconds: readFor / 1000 } : { ...this.view, state: "problem", problem: "silence" });
		} else if (typeof problem === "string" && ["starting", "asking", "downloading", "listening", "working"].includes(this.view.state)) {
			this.#down = false;
			const why = problem === "silence" && this.#heardFor < shortestWords ? "late" : problem === "silence" && Number(message.loudest) <= noSound ? "mute" : problem === "speech" && this.#heardFrom === undefined ? "no-start" : problem;
			this.#set({ ...this.view, state: "problem", problem: why });
		}
	}
}

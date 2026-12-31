import streamDeck, {
	action, SingletonAction,
	type DidReceiveSettingsEvent, type KeyAction, type KeyDownEvent, type KeyUpEvent, type PropertyInspectorDidAppearEvent, type SendToPluginEvent, type WillAppearEvent, type WillDisappearEvent,
} from "@elgato/streamdeck";
import type { JsonValue } from "@elgato/utils";
import { execFile } from "node:child_process";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { answer, chatLink, isValidId, listAgents, listPending, sendMessage, type Outcome } from "./openbot.js";
import { fewest, layout, nameOf, type Cell } from "./page.js";
import type { Request } from "./pending.js";
import { getPortraits, portraitOf } from "./portraits.js";
import { Team, type Saved } from "./team.js";
import { drawAgent, drawCell, drawShow, drawSpoken, stateText, type Tile } from "./tile.js";
import { Voice } from "./voice.js";

/** Without press and talk a key works as in version 0.1: a press opens the chat. */
type Settings = { agentId?: string; press?: "chat" | "page"; talk?: boolean };
type Key = {
	action: KeyAction<Settings>; device: string; place: number; settings: Settings; agentId?: string; shows: "agent" | "openbot" | "room"; look?: string;
	/** On the page of an agent: what the key does now, and since when. */
	cell?: Cell; cellSince: number;
};
/** The page of one agent. It takes the keys of this plugin on one device until the user goes back. */
type Page = { key: Key; agentId: string; used: number; request?: Request; waiting: number; number: number; outcome?: Outcome | "sending"; sentUntil: number; noAnswer: boolean; /** The place of the "Talk" key that the user held last. */ talkAt?: number };

const plugin = "com.pawelnowakecommerce.agent-keys-openbot";
const team = new Team();
/** The keys that the user sees now. */
const keys = new Map<string, Key>();
const pictures = new Map<string, Promise<string>>();
const steps = 3;
let step = 0;
let lastCheck = 0;
let hadKeys = false;
let checking: Promise<void> | undefined;
let loaded: Promise<void>;
/** False when the saved settings could not be read: then they are not written over. */
let canSave = false;
let page: Page | undefined;
let pageCount = 0;
/** The key that talks while it is down, and the key that may become a hold. */
let held: string | undefined;
let pressing: { id: string; timer: NodeJS.Timeout; sends?: boolean } | undefined;

const holdAfter = 350;
/** After a change of the page, an answer key takes no press for a moment. */
const settle = 1000;
const closeAfter = 60_000;

const voice = new Voice({
	helper: join(dirname(fileURLToPath(import.meta.url)), "AgentKeysVoice.app"),
	send: sendMessage,
	changed: () => void update(),
	isShown: (place) => {
		if (place === "page") return page !== undefined && page.agentId === voice.view.agentId;
		const key = keys.get(place);
		return key !== undefined && !key.cell && key.agentId === voice.view.agentId;
	},
	log: (text) => streamDeck.logger.info(text),
});

/** Asks OpenBot, then draws what changed. A second call waits for the same answer. */
function check(): Promise<void> {
	return (checking ??= (async () => {
		try {
			await loaded;
			lastCheck = Date.now();
			const before = team.problem;
			const news = team.update(await listAgents());
			if (team.problem !== before) streamDeck.logger.info(`OpenBot: ${team.problem ?? "connected"}`);
			if (news) await save();
			await giveAgents();
			await drawAll();
			if (news || team.problem !== before) await tellPanel();
			void showPortraits();
		} catch (error) {
			streamDeck.logger.error(`The check failed: ${error instanceof Error ? error.name : "unknown"}`);
		} finally {
			checking = undefined;
		}
	})());
}

let asking = false;
/** Gets the avatars from OpenBot for the agents on the keys. Beside the check, so the states never wait for a picture. */
async function showPortraits(): Promise<void> {
	if (asking || team.problem) return;
	asking = true;
	try {
		if (!(await getPortraits(team.avatarsOf([...keys.values()].flatMap((key) => key.agentId ?? []))))) return;
		await drawAll();
		await tellPanel();
	} catch (error) {
		streamDeck.logger.error(`The avatars did not come: ${error instanceof Error ? error.name : "unknown"}`);
	} finally {
		asking = false;
	}
}

const save = async () => void (canSave && (await streamDeck.settings.setGlobalSettings(team.save())));

/** The keys that a page can use, the one that opened it first, then in reading order. */
const keysFor = (first: Key) => [first, ...[...keys.values()].filter((key) => key !== first && key.device === first.device).sort((a, b) => a.place - b.place)];

function openPage(key: Key, agentId: string): void {
	voice.clear(); // The page covers the words that wait on a key.
	page = { key, agentId, used: Date.now(), waiting: 0, number: ++pageCount, sentUntil: 0, noAnswer: false };
	void update();
	void askPending();
}

function closePage(): void {
	if (!page) return;
	if (voice.place === "page") voice.clear();
	page = undefined;
	void update();
}

/** Gives each key of the page its part, then draws what changed. */
async function update(): Promise<void> {
	const parts = new Map<Key, Cell>();
	if (page) {
		const mine = keysFor(page.key);
		const view = team.view(page.agentId);
		const { works, queued, routines } = team.facts(page.agentId);
		const cells = layout({
			...page, count: mine.length, facts: { state: stateText(view.state), works, ended: view.age, queued, routines },
			justSent: Date.now() < page.sentUntil, voice: voice.place === "page" ? voice.of(page.agentId) : undefined, canTalk: voice.isPossible && !team.viewOnly(page.agentId), viewOnly: team.viewOnly(page.agentId),
		});
		mine.forEach((key, i) => parts.set(key, cells[i]!));
	}
	for (const key of keys.values()) {
		const cell = parts.get(key);
		if ((cell && nameOf(cell)) !== (key.cell && nameOf(key.cell))) key.cellSince = Date.now();
		key.cell = cell;
	}
	await drawAll();
}

/** What the agent of the open page waits for. */
async function askPending(): Promise<void> {
	const asked = page;
	if (!asked) return;
	const found = team.viewOnly(asked.agentId) ? [] : await listPending(asked.agentId);
	if (page !== asked) return;
	// Without an answer the page shows no request: an old one must not be approved.
	const next = found?.[0];
	asked.noAnswer = found === null;
	asked.waiting = found?.length ?? 0;
	if (JSON.stringify(next) !== JSON.stringify(asked.request)) {
		asked.request = next;
		asked.number = ++pageCount;
		asked.outcome = undefined;
	}
	await update();
}

async function sendAnswer(key: Key, cell: Extract<Cell, { kind: "yes" | "no" | "choice" }>): Promise<void> {
	const now = page;
	const request = now?.request;
	if (!now || !request || !cell.active || cell.number !== now.number || now.outcome || Date.now() - key.cellSince < settle) return;
	now.outcome = "sending";
	void update();
	const outcome = await answer(request, cell.kind !== "no", cell.kind === "choice" ? request.choices[cell.index]?.label : undefined);
	streamDeck.logger.info(`Answer: ${outcome}.`);
	if (page !== now) return;
	if (now.number === cell.number) now.outcome = outcome;
	if (outcome === "sent") now.sentUntil = Date.now() + 2000;
	await update();
	await askPending();
}

/** A new key takes the next agent and keeps it. */
async function giveAgents(): Promise<void> {
	let news = false;
	for (const key of keys.values()) {
		if (key.shows !== "agent") continue;
		if (key.agentId) {
			news = team.give(key.agentId) || news;
			continue;
		}
		key.agentId = team.next([...keys.values()].flatMap((other) => other.agentId ?? []));
		if (!key.agentId) continue;
		news = true;
		await keep(key, { agentId: key.agentId });
	}
	if (news) await save();
}

async function keep(key: Key, change: Settings): Promise<void> {
	key.settings = { ...key.settings, ...change };
	await key.action.setSettings(key.settings);
}

function picture(look: string, draw: () => Promise<string>): Promise<string> {
	let result = pictures.get(look);
	if (!result) {
		if (pictures.size >= 150) pictures.clear();
		pictures.set(look, (result = draw()));
		result.catch(() => pictures.delete(look));
	}
	return result;
}

/** Sends a picture only when the key must look different. */
async function drawKey(key: Key): Promise<void> {
	const back = key.cell?.kind === "back";
	const agentId = back ? page?.agentId : key.agentId;
	const view = team.view(agentId);
	const tile: Tile = { ...view, id: agentId, ...(view.state === "working" && !back && { phase: step / steps }) };
	const said = voice.place === key.action.id ? voice.of(agentId) : undefined;
	const { cell } = key;
	const [look, draw] =
		cell && cell.kind !== "back" ? [JSON.stringify(cell), () => drawCell(cell)]
		: back ? [`back ${JSON.stringify({ ...tile, state: "", age: "" })}`, () => drawAgent(tile, true)]
		: key.shows === "room" ? ["room", () => drawCell({ kind: "empty" })]
		: key.shows === "openbot" ? [`openbot ${team.problem}`, () => drawShow(team.problem)]
		: said ? [JSON.stringify([tile.name, tile.character, tile.portrait, said]), () => drawSpoken(tile, said)]
		: [JSON.stringify(tile), () => drawAgent(tile)];
	if (key.look === look) return;
	key.look = look;
	const image = await picture(look, draw);
	// The key can have changed meanwhile, and then a newer picture is on its way.
	if (key.look === look && keys.get(key.action.id) === key) await key.action.setImage(image);
}

const drawAll = () => Promise.all([...keys.values()].map(drawKey));

const working = () => [...keys.values()].filter((key) => key.shows === "agent" && !key.cell && team.view(key.agentId).state === "working");

/** Moves the dots. Elgato asks for at most 10 pictures a second, so with many working agents the dots move slower. */
function move(): void {
	const moving = working();
	if (moving.length > 0) {
		step = (step + 1) % steps;
		void Promise.all(moving.map(drawKey));
	}
	setTimeout(move, Math.max(400, moving.length * 125));
}

/** Every 2 s while a key is visible, 5 s while OpenBot does not answer. On another page 10 s, to see when an agent ends its work. */
setInterval(() => {
	const every = keys.size === 0 ? 10_000 : team.problem ? 5_000 : 2_000;
	if (hadKeys && Date.now() - lastCheck >= every - 100) {
		void check();
		void askPending();
	}
	// A page that nobody uses gives the keys back.
	if (page && !page.request && voice.view.state === "off" && Date.now() - page.used > closeAfter) closePage();
	else if (page) void update();
}, 1_000);

function open(key: Pick<KeyAction<Settings>, "showAlert">, agentId?: string): void {
	const link = isValidId(agentId) ? [chatLink(agentId)] : [];
	execFile((TESTING && process.env.AGENT_KEYS_OPEN) || "/usr/bin/open", ["-b", "app.openbot.desktop", ...link], (error) => {
		if (!error) return;
		streamDeck.logger.error("OpenBot did not open.");
		void key.showAlert();
	});
}

/** Gives the settings panel all that it shows. */
async function tellPanel(): Promise<void> {
	const id = streamDeck.ui.action?.id;
	const key = id ? keys.get(id) : undefined;
	if (key?.shows !== "agent") return;
	await streamDeck.ui.sendToPropertyInspector({
		agents: team.list().map(({ id, name, character = "", portrait, access, viewOnly }) => ({ id, name, character: portrait ? "" : character, portrait, access, viewOnly })),
		agentId: key.agentId ?? "",
		press: key.settings.press ?? "chat",
		talk: key.settings.talk === true,
		canTalk: voice.isPossible,
		room: keysFor(key).length >= fewest,
		chosen: key.agentId ? team.chosen(key.agentId) : false,
		canBeReal: key.agentId !== undefined && portraitOf(key.agentId) !== undefined,
		problem: team.problem ?? "",
	});
}

class KeyOnBoard extends SingletonAction<Settings> {
	protected readonly shows: Key["shows"] = "agent";

	override async onWillAppear(ev: WillAppearEvent<Settings>): Promise<void> {
		if (!ev.action.isKey()) return;
		hadKeys = true;
		const { settings } = ev.payload;
		const { column = 0, row = 0 } = ev.action.coordinates ?? {};
		const key: Key = { action: ev.action, device: ev.action.device.id, place: row * 100 + column, settings, shows: this.shows, agentId: isValidId(settings.agentId) ? settings.agentId : undefined, cellSince: 0 };
		keys.set(ev.action.id, key);
		await loaded;
		await giveAgents();
		await update();
		await check();
	}

	/** The user went to another page of the deck: nothing that they cannot see any more may go to an agent. */
	override onWillDisappear(ev: WillDisappearEvent<Settings>): void {
		const key = keys.get(ev.action.id);
		keys.delete(ev.action.id);
		if (pressing?.id === ev.action.id) stopPressing();
		if (voice.place === ev.action.id) voice.clear();
		if (held === ev.action.id) held = undefined;
		if (page && key?.device === page.key.device) closePage();
	}

	override onKeyDown(ev: KeyDownEvent<Settings>): void {
		const key = keys.get(ev.action.id);
		if (!key) return;
		if (held === ev.action.id) {
			// The release before this press got lost.
			held = undefined;
			voice.release();
		}
		if (key.cell) return pressCell(key, key.cell);
		if (key.shows === "room") return;
		const { agentId } = key;
		if (voice.place === ev.action.id && voice.of(agentId)?.state === "text") return voice.clear();
		if (!agentId || !key.settings.talk || !voice.isPossible || team.viewOnly(agentId)) return pressKey(key);
		stopPressing();
		pressing = { id: ev.action.id, timer: setTimeout(() => {
			pressing = undefined;
			held = ev.action.id;
			voice.press(agentId, ev.action.id);
		}, holdAfter) };
	}

	override onKeyUp(ev: KeyUpEvent<Settings>): void {
		if (held === ev.action.id) {
			held = undefined;
			return voice.release();
		}
		if (pressing?.id !== ev.action.id) return;
		if (pressing.sends) voice.sendNow();
		const { sends } = pressing;
		stopPressing();
		if (sends) return;
		const key = keys.get(ev.action.id);
		if (key) pressKey(key);
	}
}

/** Words for the agent before do not go when the key gets another one. */
function giveAgent(key: Key, agentId?: string): void {
	if (key.agentId !== agentId && voice.place === key.action.id) voice.clear();
	key.agentId = agentId;
}

function stopPressing(): void {
	clearTimeout(pressing?.timer);
	if (pressing?.sends) voice.resume();
	pressing = undefined;
}

/** A short press on a key that is not part of a page. */
function pressKey(key: Key): void {
	if (key.agentId && key.settings.press === "page" && !team.problem && keysFor(key).length >= fewest) openPage(key, key.agentId);
	else open(key.action, key.agentId);
}

function pressCell(key: Key, cell: Cell): void {
	if (!page) return;
	page.used = Date.now();
	switch (cell.kind) {
		case "back": return closePage();
		case "chat": return open(key.action, page.agentId);
		case "clear": return voice.clear();
		case "talk": {
			const { agentId } = page;
			const talk = () => {
				if (page) page.talkAt = keysFor(page.key).indexOf(key);
				held = key.action.id;
				voice.press(agentId, "page");
			};
			// While the words wait, a short press sends them and a hold records again.
			if (!voice.pause()) return talk();
			stopPressing();
			pressing = { id: key.action.id, sends: true, timer: setTimeout(() => {
				pressing = undefined;
				// "Clear" can come first, and then a key that is still down does not record.
				if (page?.agentId === agentId && voice.view.state === "text") talk();
			}, holdAfter) };
			return;
		}
		case "yes": case "no": case "choice": return void sendAnswer(key, cell);
	}
}

/** One agent. A press opens its chat, or its page when the user chose that. */
@action({ UUID: `${plugin}.agent` })
class AgentKey extends KeyOnBoard {
	override async onDidReceiveSettings(ev: DidReceiveSettingsEvent<Settings>): Promise<void> {
		const key = keys.get(ev.action.id);
		if (!key) return;
		key.settings = ev.payload.settings;
		giveAgent(key, isValidId(key.settings.agentId) ? key.settings.agentId : undefined);
		await drawKey(key);
	}

	override async onPropertyInspectorDidAppear(_: PropertyInspectorDidAppearEvent<Settings>): Promise<void> {
		await tellPanel();
	}

	/** From the settings panel: {show}, {agentId}, {press}, {talk} or {character}, where null means automatic. */
	override async onSendToPlugin(ev: SendToPluginEvent<JsonValue, Settings>): Promise<void> {
		const key = keys.get(ev.action.id);
		const message = ev.payload as { show?: boolean; agentId?: unknown; press?: unknown; talk?: unknown; character?: unknown } | null;
		if (!key || !message) return;
		if (message.show) await check();
		if (isValidId(message.agentId)) {
			giveAgent(key, message.agentId);
			await keep(key, { agentId: message.agentId });
			team.give(message.agentId);
			await save();
		}
		if (message.press === "chat" || message.press === "page") await keep(key, { press: message.press });
		if (typeof message.talk === "boolean") await keep(key, { talk: message.talk });
		const { character } = message;
		if (key.agentId && (character === null || typeof character === "string") && team.choose(key.agentId, character)) await save();
		await drawAll();
		await tellPanel();
	}
}

@action({ UUID: `${plugin}.openbot` })
class ShowOpenBotKey extends KeyOnBoard {
	protected override readonly shows = "openbot";
}

/** An empty key that gives the page of an agent more room. */
@action({ UUID: `${plugin}.room` })
class RoomKey extends KeyOnBoard {
	protected override readonly shows = "room";
}

streamDeck.actions.registerAction(new AgentKey());
streamDeck.actions.registerAction(new RoomKey());
streamDeck.actions.registerAction(new ShowOpenBotKey());
streamDeck.system.onSystemDidWakeUp(() => {
	for (const key of keys.values()) key.look = undefined;
	void check();
});
loaded = streamDeck
	.connect()
	.then(async () => {
		team.load(await streamDeck.settings.getGlobalSettings<Saved>());
		canSave = true;
	})
	.catch(() => void streamDeck.logger.error("The saved settings could not be read."));
move();

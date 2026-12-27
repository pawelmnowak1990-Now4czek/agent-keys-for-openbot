import streamDeck, {
	action, SingletonAction,
	type DidReceiveSettingsEvent, type KeyAction, type KeyDownEvent, type PropertyInspectorDidAppearEvent, type SendToPluginEvent, type WillAppearEvent, type WillDisappearEvent,
} from "@elgato/streamdeck";
import type { JsonValue } from "@elgato/utils";
import { execFile } from "node:child_process";
import { chatLink, isValidId, listAgents } from "./openbot.js";
import { Team, type Saved } from "./team.js";
import { drawAgent, drawShow, type Tile } from "./tile.js";

type Settings = { agentId?: string };
type Key = { action: KeyAction<Settings>; agentId?: string; shows: "agent" | "openbot"; look?: string };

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
		} catch (error) {
			streamDeck.logger.error(`The check failed: ${error instanceof Error ? error.name : "unknown"}`);
		} finally {
			checking = undefined;
		}
	})());
}

const save = () => streamDeck.settings.setGlobalSettings(team.save());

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
		await key.action.setSettings({ agentId: key.agentId });
	}
	if (news) await save();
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
	const view = team.view(key.agentId);
	const tile: Tile = { ...view, id: key.agentId, ...(view.state === "working" && { phase: step / steps }) };
	const look = key.shows === "agent" ? JSON.stringify(tile) : `openbot ${team.problem}`;
	if (key.look === look) return;
	key.look = look;
	await key.action.setImage(await picture(look, () => (key.shows === "agent" ? drawAgent(tile) : drawShow(team.problem))));
}

const drawAll = () => Promise.all([...keys.values()].map(drawKey));

const working = () => [...keys.values()].filter((key) => key.shows === "agent" && team.view(key.agentId).state === "working");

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
	if (hadKeys && Date.now() - lastCheck >= every - 100) void check();
}, 1_000);

function open(key: Pick<KeyAction<Settings>, "showAlert">, agentId?: string): void {
	const link = isValidId(agentId) ? [chatLink(agentId)] : [];
	execFile(process.env.AGENT_KEYS_OPEN || "/usr/bin/open", ["-b", "app.openbot.desktop", ...link], (error) => {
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
		agents: team.list().map(({ id, name, character = "", access }) => ({ id, name, character, access })),
		agentId: key.agentId ?? "",
		chosen: key.agentId ? team.chosen(key.agentId) : false,
		problem: team.problem ?? "",
	});
}

class KeyOnBoard extends SingletonAction<Settings> {
	protected readonly shows: Key["shows"] = "agent";

	override async onWillAppear(ev: WillAppearEvent<Settings>): Promise<void> {
		if (!ev.action.isKey()) return;
		hadKeys = true;
		const { agentId } = ev.payload.settings;
		const key: Key = { action: ev.action, shows: this.shows, agentId: isValidId(agentId) ? agentId : undefined };
		keys.set(ev.action.id, key);
		await loaded;
		await giveAgents();
		await drawKey(key);
		await check();
	}

	override onWillDisappear(ev: WillDisappearEvent<Settings>): void {
		keys.delete(ev.action.id);
	}

	override onKeyDown(ev: KeyDownEvent<Settings>): void {
		open(ev.action, keys.get(ev.action.id)?.agentId);
	}
}

/** One agent. A press opens its chat. Nothing goes to the agent. */
@action({ UUID: `${plugin}.agent` })
class AgentKey extends KeyOnBoard {
	override async onDidReceiveSettings(ev: DidReceiveSettingsEvent<Settings>): Promise<void> {
		const key = keys.get(ev.action.id);
		if (!key) return;
		key.agentId = isValidId(ev.payload.settings.agentId) ? ev.payload.settings.agentId : undefined;
		await drawKey(key);
	}

	override async onPropertyInspectorDidAppear(_: PropertyInspectorDidAppearEvent<Settings>): Promise<void> {
		await tellPanel();
	}

	/** From the settings panel: {show}, {agentId} or {character}, where null means automatic. */
	override async onSendToPlugin(ev: SendToPluginEvent<JsonValue, Settings>): Promise<void> {
		const key = keys.get(ev.action.id);
		const message = ev.payload as { show?: boolean; agentId?: unknown; character?: unknown } | null;
		if (!key || !message) return;
		if (message.show) await check();
		if (isValidId(message.agentId)) {
			key.agentId = message.agentId;
			await key.action.setSettings({ agentId: message.agentId });
			team.give(message.agentId);
			await save();
		}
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

streamDeck.actions.registerAction(new AgentKey());
streamDeck.actions.registerAction(new ShowOpenBotKey());
streamDeck.system.onSystemDidWakeUp(() => {
	for (const key of keys.values()) key.look = undefined;
	void check();
});
loaded = streamDeck
	.connect()
	.then(async () => team.load(await streamDeck.settings.getGlobalSettings<Saved>()))
	.catch(() => void streamDeck.logger.error("The saved settings could not be read."));
move();

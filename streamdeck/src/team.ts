// What the plugin knows about the agents: names, characters, states, and when each one ended its work. No Stream Deck here.
import { queue } from "./characters.js";
import { portraitOf } from "./portraits.js";
import { cleanName, isValidId, type Agent, type Answer, type Problem, type Status } from "./openbot.js";

export type TeamProblem = Problem | "checking" | "no-agents";
export type View = { name: string; state: Status | TeamProblem | "no-access"; character?: string; age?: string; /** The avatar from OpenBot. It comes before the character. */ portrait?: string };

type Known = Partial<Pick<Agent, "since" | "queued" | "routines" | "viewOnly" | "avatarVersion">> & { id: string; name: string; character?: string; chosen: boolean; given: boolean; seen: number; status: Status; inTurn: boolean; ended?: number };
/** What Stream Deck keeps for the plugin between two starts. */
export type Saved = { agents?: { id: string; name: string; character?: string; chosen?: boolean; given?: boolean; seen: number }[] };

const longestGap = 15_000; // With a longer break between two answers, the plugin did not see when the work ended.
const day = 86_400_000;

/** Short time: "<1m", "47m", "3h", "2d". */
export function age(ms: number): string {
	const minutes = Math.floor(ms / 60_000);
	return minutes < 1 ? "<1m" : minutes < 60 ? `${minutes}m` : minutes < 1440 ? `${Math.floor(minutes / 60)}h` : `${Math.floor(minutes / 1440)}d`;
}

export class Team {
	problem?: TeamProblem = "checking";
	#known: Known[] = [];
	#listed = new Set<string>();
	#received = 0;
	#saved = 0;

	constructor(private readonly now: () => number = Date.now) {}

	load(saved: Saved): void {
		for (const item of Array.isArray(saved?.agents) ? saved.agents.slice(0, 1000) : []) {
			if (!isValidId(item?.id) || this.#find(item.id)) continue;
			const character = queue.includes(item.character ?? "") ? item.character : undefined;
			this.#known.push({ id: item.id, name: cleanName(item.name, item.id), character, chosen: !!character && item.chosen === true, given: item.given === true, seen: Number(item.seen) || this.now(), status: "unknown", inTurn: false });
		}
	}

	save(): Saved {
		this.#saved = this.now();
		return { agents: this.#known.map(({ id, name, character, chosen, given, seen }) => ({ id, name, ...(character && { character }), chosen, given, seen })) };
	}

	/** Takes an answer of OpenBot. True when there is something new to save. */
	update({ agents, problem }: Answer): boolean {
		this.problem = problem ?? (agents.length === 0 ? "no-agents" : undefined);
		if (!agents) return false;
		const now = this.now();
		const sawTheEnd = now - this.#received <= longestGap;
		this.#received = now;
		this.#listed = new Set(agents.map((agent) => agent.id));
		const before = this.#key();
		const old = this.#known;
		this.#known = agents.map((agent: Agent) => {
			const known = old.find((item) => item.id === agent.id);
			const ended = agent.inTurn ? undefined : known?.inTurn && sawTheEnd ? now : known?.ended;
			return { chosen: false, given: false, ...known, ...agent, seen: now, ended };
		});
		// An agent that OpenBot does not list for 30 days loses its place and its character.
		this.#known.push(...old.filter((item) => !this.#listed.has(item.id) && now - item.seen < 30 * day).slice(0, 500));
		for (const item of this.#known) item.character ??= this.#firstFree(item.id);
		return before !== this.#key() || now - this.#saved > day;
	}

	/** All agents, those that OpenBot lists now first. */
	list() {
		return this.#known.map(({ id, name, character, chosen }) => ({ id, name, character, portrait: !chosen && !!portraitOf(id), access: this.#listed.has(id), viewOnly: this.viewOnly(id) }));
	}

	/** These agents, for their avatars in OpenBot. */
	avatarsOf = (ids: string[]) => this.#known.filter((item) => ids.includes(item.id) && this.#listed.has(item.id));

	chosen = (id: string) => this.#find(id)?.chosen ?? false;

	/** The user chooses a character, or null for "automatic". The other agents keep theirs, also when two are then the same. */
	choose(id: string, character: string | null): boolean {
		const known = this.#find(id);
		if (!known || (character !== null && !queue.includes(character))) return false;
		if (character !== null) known.character = character;
		else if (known.chosen) known.character = this.#firstFree(id);
		known.chosen = character !== null;
		return true;
	}

	/** The agent for a new key: one that never had a key, else one that is not on the keys now, else the first one. */
	next(onKeys: string[]): string | undefined {
		if (this.problem) return undefined;
		const listed = this.#known.filter((item) => this.#listed.has(item.id));
		const free = listed.filter((item) => !onKeys.includes(item.id));
		const next = free.find((item) => !item.given) ?? free[0] ?? listed[0];
		if (next) next.given = true;
		return next?.id;
	}

	/** This agent has a key now, so a new key takes another one. True when that is new. */
	give(id: string): boolean {
		const known = this.#find(id);
		if (!known || known.given) return false;
		return (known.given = true);
	}

	view(id: string | undefined): View {
		const known = id === undefined ? undefined : this.#find(id);
		const portrait = known && !known.chosen ? portraitOf(known.id) : undefined;
		const view = { name: known?.name ?? "OpenBot", character: known?.character, ...(portrait && { portrait }) };
		if (this.problem && (this.problem !== "no-agents" || !id)) return { ...view, state: this.problem };
		if (!id) return { ...view, state: "checking" };
		if (!known || !this.#listed.has(id)) return { ...view, state: "no-access" };
		return { ...view, state: known.status, ...(known.status === "ready" && known.ended !== undefined && { age: age(this.now() - known.ended) }) };
	}

	/** The user lets programs only see this agent: no answers and no voice. */
	viewOnly = (id: string | undefined) => id !== undefined && this.#find(id)?.viewOnly === true;

	/** For the page of the agent. */
	facts(id: string) {
		const known = this.#find(id);
		return { works: known?.inTurn && known.since ? age(this.now() - known.since) : undefined, queued: known?.queued ?? 0, routines: known?.routines ?? 0 };
	}

	#find = (id: string) => this.#known.find((item) => item.id === id);

	#firstFree(exceptId: string): string | undefined {
		const taken = new Set(this.#known.filter((item) => item.id !== exceptId).map((item) => item.character));
		return queue.find((character) => !taken.has(character));
	}

	#key = () => JSON.stringify(this.#known.map(({ id, name, character }) => [id, name, character]));
}

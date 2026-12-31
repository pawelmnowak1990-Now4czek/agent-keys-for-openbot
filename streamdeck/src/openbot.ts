// Talks to OpenBot on this Mac. It reads what the agents do. It sends only what the user does with a key: an answer, or the words
// that they spoke.
import { readFile } from "node:fs/promises";
import { homedir } from "node:os";
import { join } from "node:path";
import { randomUUID } from "node:crypto";
import { parsePending, type Request } from "./pending.js";

export type Status = "ready" | "queued" | "working" | "needs-person" | "unknown";
/** inTurn: the agent has started a task and has not ended it, also while it waits for the user. */
export type Agent = { id: string; name: string; status: Status; inTurn: boolean; since?: number; queued: number; routines: number; /** From OpenBot 0.98: the user lets programs only see this agent. */ viewOnly?: boolean; /** The mark of the avatar in OpenBot, from version 0.97. */ avatarVersion?: string };
/** What became of an answer or a message. "unclear": OpenBot may have it or not. */
export type Outcome = "sent" | "expired" | "access" | "limit" | "unclear";
export type Problem = "offline" | "no-answer" | "old-openbot";
export type Answer = { agents: Agent[]; problem?: undefined } | { agents?: undefined; problem: Problem };

type Connection = { url: string; token: string };

const folder = () => (TESTING && process.env.OPENBOT_AUTOMATION_DIR) || join(homedir(), "Library", "Application Support", "OpenBot", "automation");

/** The token may go only to this computer: http on 127.0.0.1, ::1 or localhost, without a login in the address. */
export function isLocal(address: string): boolean {
	if (!URL.canParse(address)) return false;
	const { protocol, hostname, username, password } = new URL(address);
	return protocol === "http:" && !username && !password && ["127.0.0.1", "[::1]", "localhost"].includes(hostname);
}

export const isValidId = (id: unknown): id is string => typeof id === "string" && /^[A-Za-z0-9._:-]{1,128}$/.test(id);

/** The link that opens the chat of this agent in OpenBot. */
export const chatLink = (id: string) => `openbot://chat/local/${id}`;

async function readConnection(): Promise<Connection | null> {
	try {
		const [url, token] = (await Promise.all(["url", "token"].map((file) => readFile(join(folder(), file), "utf8")))).map((text) => text.trim());
		return url && token && isLocal(url) && !/\p{Cc}/u.test(token) ? { url: url.replace(/\/+$/, ""), token } : null;
	} catch {
		return null;
	}
}

/** One line, at most 80 characters, without control characters and marks that change the direction of the text. */
export function cleanName(name: unknown, id: string): string {
	const clean = (typeof name === "string" ? name.slice(0, 1000) : "").replace(/[\u061C\u200E\u200F\u202A-\u202E\u2066-\u2069\uFEFF]/g, "").replace(/[\s\p{Cc}]+/gu, " ").trim();
	const letters = [...new Intl.Segmenter().segment(clean)].map((part) => part.segment);
	return (letters.length > 80 ? letters.slice(0, 80).join("").trimEnd() + "…" : clean) || id.slice(0, 14);
}

function parse(data: unknown): Answer {
	if (!Array.isArray(data)) return { problem: "no-answer" };
	const found = data.slice(0, 500).filter((item) => isValidId(item?.id));
	if (found.some((item) => typeof item.status !== "string")) return { problem: "old-openbot" };
	return {
		agents: found.map((item) => ({
			id: item.id,
			name: cleanName(item.name, item.id),
			status: ["ready", "queued", "working", "needs-person"].includes(item.status) ? item.status : "unknown",
			inTurn: item.status === "working" || typeof item.turnStartedAt === "string",
			since: Date.parse(item.turnStartedAt) || undefined,
			queued: Number(item.queuedMessages) || 0,
			routines: Array.isArray(item.routines) ? item.routines.length : 0,
			viewOnly: item.access === "view",
			avatarVersion: typeof item.avatarVersion === "string" && item.avatarVersion.length <= 128 ? item.avatarVersion || undefined : undefined,
		})),
	};
}

const ask = (connection: Connection, path: string, timeout: number, body?: string) =>
	fetch(connection.url + path, {
		headers: { Authorization: `Bearer ${connection.token}`, ...(body !== undefined && { "Content-Type": "application/json" }) },
		redirect: "error",
		signal: AbortSignal.timeout(timeout),
		...(body !== undefined && { method: "POST", body }),
	});

const isSame = (a: Connection, b: Connection) => a.url === b.url && a.token === b.token;

/**
 * OpenBot makes a new address and token at each start, so the files are read before each request.
 * When they change during a request, it is repeated once.
 */
async function read<T>(path: string, use: (data: any) => T, timeout: number, asBytes = false): Promise<T | Problem> {
	let connection = await readConnection();
	if (!connection) return "offline";
	for (let again = true; ; again = false) {
		try {
			const reply = await ask(connection, path, timeout);
			if (reply.ok) return use(asBytes ? Buffer.from(await reply.arrayBuffer()) : await reply.json());
		} catch {
			// No answer, a redirect or no JSON: the same for the user. The error can have the address, so it is not logged.
		}
		const next = again ? await readConnection() : null;
		if (!next || isSame(next, connection)) return "no-answer";
		connection = next;
	}
}

export async function listAgents(timeout = 5000): Promise<Answer> {
	const answer = await read("/v1/agents", parse, timeout);
	return typeof answer === "string" ? { problem: answer } : answer;
}

const pathOf = (agentId: string) => {
	if (!isValidId(agentId) || !/[^.]/.test(agentId)) throw new Error("This agent id cannot be used.");
	return `/v1/agents/${agentId}`;
};

/** The side of the avatar on a key of 288 pixels. */
export const avatarSide = 168;

/** The avatar that the agent has in OpenBot, a PNG as base64. Null when there is none, or when it is not such a picture. */
export async function getAvatar(agentId: string): Promise<string | null> {
	const isPicture = (data: Buffer) => data.length > 33 && data.length <= 1_000_000 && data.readBigUInt64BE(0) === 0x89504e470d0a1a0an && data.readUInt32BE(16) === avatarSide && data.readUInt32BE(20) === avatarSide;
	const found = await read(`${pathOf(agentId)}/avatar?size=${avatarSide}`, (data: Buffer) => ({ picture: isPicture(data) ? data.toString("base64") : null }), 5000, true);
	return typeof found === "string" ? null : found.picture;
}

/** What the agent asks the user. Null without an answer: an old request must not be approved. */
export async function listPending(agentId: string): Promise<Request[] | null> {
	const answer = await read(`${pathOf(agentId)}/pending`, (data) => parsePending(agentId, data), 5000);
	return typeof answer === "string" ? null : answer;
}

/** Sends the answer of the user: the label of the choice, or yes or no. Without a clear reply it is not repeated. */
export async function answer(request: Request, accept: boolean, choice?: string): Promise<Outcome> {
	const id = encodeURIComponent(request.id);
	const path = `${pathOf(request.agentId)}/${request.kind === "approval" ? `approvals/${id}/respond` : `prompts/${id}/answer`}`;
	const body = JSON.stringify(request.kind === "approval" ? { decision: accept ? "accept" : "decline" } : { answers: { [request.questionId]: [choice] } });
	let connection = await readConnection();
	for (let again = true; connection; again = false) {
		try {
			const { status } = await ask(connection, path, 10_000, body);
			if (status === 200) return "sent";
			if (status === 403) return "access";
			if (status === 404 || status === 409) return "expired";
			const next = status === 401 && again ? await readConnection() : null;
			if (!next || isSame(next, connection)) return "unclear";
			connection = next; // OpenBot refused the old token and did nothing, so one more try is safe.
		} catch {
			return "unclear";
		}
	}
	return "unclear";
}

/** Sends the words that the user spoke. OpenBot takes a message with the same key only once, so one more try is safe. */
export async function sendMessage(agentId: string, text: string): Promise<Outcome> {
	const body = JSON.stringify({ text, clientMessageId: `agent-keys-${randomUUID()}` });
	for (let i = 0; i < 2; i++) {
		const connection = await readConnection();
		if (!connection) break;
		try {
			const { status } = await ask(connection, `${pathOf(agentId)}/messages`, 10_000, body);
			if (status === 200 || status === 202) return "sent";
			if (status === 403 || status === 404) return "access";
			if (status === 429) return "limit";
		} catch {
			// One more try.
		}
	}
	return "unclear";
}

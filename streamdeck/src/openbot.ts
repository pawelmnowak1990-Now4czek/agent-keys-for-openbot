// Reads what the agents do from OpenBot on this Mac. It only reads: GET is the only request here.
import { readFile } from "node:fs/promises";
import { homedir } from "node:os";
import { join } from "node:path";

export type Status = "ready" | "queued" | "working" | "needs-person" | "unknown";
/** inTurn: the agent has started a task and has not ended it, also while it waits for the user. */
export type Agent = { id: string; name: string; status: Status; inTurn: boolean };
export type Problem = "offline" | "no-answer" | "old-openbot";
export type Answer = { agents: Agent[]; problem?: undefined } | { agents?: undefined; problem: Problem };

type Connection = { url: string; token: string };

const folder = () => process.env.OPENBOT_AUTOMATION_DIR || join(homedir(), "Library", "Application Support", "OpenBot", "automation");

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
	const clean = (typeof name === "string" ? name : "").replace(/[\u061C\u200E\u200F\u202A-\u202E\u2066-\u2069\uFEFF]/g, "").replace(/[\s\p{Cc}]+/gu, " ").trim();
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
		})),
	};
}

/**
 * OpenBot makes a new address and token at each start, so the files are read before each request.
 * When they change during a request, it is repeated once.
 */
export async function listAgents(timeout = 5000): Promise<Answer> {
	let connection = await readConnection();
	if (!connection) return { problem: "offline" };
	for (let again = true; ; again = false) {
		try {
			const reply = await fetch(`${connection.url}/v1/agents`, {
				headers: { Authorization: `Bearer ${connection.token}` },
				redirect: "error",
				signal: AbortSignal.timeout(timeout),
			});
			if (reply.ok) return parse(await reply.json());
		} catch {
			// No answer, a redirect or no JSON: the same for the user. The error can have the address, so it is not logged.
		}
		const next = again ? await readConnection() : null;
		if (!next || (next.url === connection.url && next.token === connection.token)) return { problem: "no-answer" };
		connection = next;
	}
}

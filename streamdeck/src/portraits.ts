// The avatars that the agents have in OpenBot. Only in memory: after a start the plugin asks for them again.
import { getAvatar } from "./openbot.js";

const pictures = new Map<string, { version: string; data?: string; again: number }>();
const retry = 300_000;

/** The name of the avatar that this agent shows, for tile.ts. Undefined while OpenBot did not give one. */
export const portraitOf = (id: string): string | undefined => {
	const found = pictures.get(id);
	return found?.data ? `${id} ${found.version}` : undefined;
};

export const pictureOf = (portrait: string): string | undefined => pictures.get(portrait.slice(0, portrait.indexOf(" ")))?.data;

/** Gets the avatars that are new or changed. True when a key can look different now. The old one stays until the new one is here. */
export async function getPortraits(agents: { id: string; avatarVersion?: string }[], now = Date.now()): Promise<boolean> {
	let news = false;
	for (const { id, avatarVersion: version } of agents) {
		const old = pictures.get(id);
		if (!version || (old?.data && old.version === version) || (old && now < old.again)) continue;
		const data = await getAvatar(id);
		news ||= data !== null;
		// Without an answer: keep the avatar from before, and ask later.
		pictures.set(id, data ? { version, data, again: 0 } : { version, ...old, again: now + retry });
	}
	return news;
}

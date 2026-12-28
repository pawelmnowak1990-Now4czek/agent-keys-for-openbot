// What an agent asks the user. The same rules as in Agent Keys for the MX Creative Keypad.
import { canShowAll, readable } from "./text.js";

export type Kind = "approval" | "question" | "browser" | "only-in-openbot";
export type Detail = { title: string; text: string };
/** label is what OpenBot expects as the answer, shown is the same without emoji. */
export type Choice = { label: string; shown: string; description: string };
/** canAnswer is false when a key cannot show all of it, or when one press is not enough: then the user answers in OpenBot. */
export type Request = { agentId: string; id: string; kind: Kind; canAnswer: boolean; details: Detail[]; questionId: string; choices: Choice[] };

type Item = Record<string, unknown>;
const isItem = (value: unknown): value is Item => typeof value === "object" && value !== null && !Array.isArray(value);
const items = (data: unknown, name: string): unknown[] => (isItem(data) && Array.isArray(data[name]) ? data[name].slice(0, 50) : []);
const text = (data: unknown, name: string) => (isItem(data) && typeof data[name] === "string" ? data[name] : "");
const onlyHas = (data: unknown, names: string[]) => isItem(data) && Object.entries(data).every(([name, value]) => value === null || names.includes(name));

/** The id goes back to OpenBot unchanged. An id that would change the path of the request is not used. */
function idOf(item: unknown): string {
	const id = isItem(item) && (typeof item.requestId === "string" || typeof item.requestId === "number") ? String(item.requestId) : "";
	return id.length <= 512 && /[^.]/.test(id) ? id : "";
}

function approval(agentId: string, item: unknown): Request {
	const details: Detail[] = [];
	const add = (title: string, words: string) => void (words.trim() && details.push({ title, text: words }));
	add("Command", text(item, "command"));
	add("Change in", text(item, "grantRoot"));
	let complete = true;
	const permissions = isItem(item) ? (item.permissions ?? null) : null;
	if (permissions !== null) {
		const files = isItem(permissions) ? permissions.fileSystem : undefined;
		complete = onlyHas(permissions, ["fileSystem", "network"]) && onlyHas(files, ["read", "write"]);
		const paths = (name: string) => items(files, name).map((path) => (typeof path === "string" ? path : JSON.stringify(path))).join("\n");
		add("Wants to read", paths("read"));
		add("Wants to write", paths("write"));
		add("Wants internet", isItem(permissions) && permissions.network === true ? "Yes" : "");
	}
	// Without one of these the user would approve something that the key does not name.
	const named = details.length > 0;
	add("In folder", text(item, "cwd"));
	add("Why", text(item, "reason"));
	// A field that this version does not know can be important, so the user reads such a request in OpenBot.
	const known =
		isItem(item) &&
		onlyHas({ ...item, truncated: item.truncated === false ? null : item.truncated ?? null }, ["requestId", "agentId", "threadId", "turnId", "kind", "command", "cwd", "reason", "grantRoot", "permissions"]) &&
		["command", "file-change", "permissions"].includes(text(item, "kind"));
	const id = idOf(item);
	return { agentId, id, kind: "approval", canAnswer: id !== "" && named && complete && known && details.every((detail) => canShowAll(detail.text)), details, questionId: "", choices: [] };
}

function prompt(agentId: string, item: unknown): Request {
	const id = idOf(item);
	const questions = items(item, "questions");
	const [question] = questions;
	if ((isItem(item) && item.requiresOpenBot === true) || !isItem(question)) return { agentId, id, kind: "only-in-openbot", canAnswer: false, details: [], questionId: "", choices: [] };
	const options = items(question, "options");
	const choices = options.map((option) => ({ label: text(option, "label"), shown: readable(text(option, "label")), description: readable(text(option, "description")) }));
	const known = onlyHas(question, ["id", "header", "question", "detail", "options", "multiSelect", "detached"]) && options.every((option) => onlyHas(option, ["label", "description"]));
	// A key leaves out emoji. A part that has nothing else would be gone without a trace.
	const gone = [text(question, "header"), text(question, "detail"), ...options.map((option) => text(option, "description"))].some((words) => words.trim() && !readable(words));
	// Without their emoji, two choices can look the same.
	const same = new Set(choices.map((choice) => JSON.stringify([choice.shown, choice.description]))).size < choices.length;
	const questionId = text(question, "id");
	const canAnswer =
		id !== "" && known && !gone && readable(text(question, "question")) !== "" && questions.length === 1 && question.multiSelect !== true && choices.length > 0 && choices.every((choice) => choice.shown !== "") && !same && questionId !== "";
	const words = readable([text(question, "question"), text(question, "detail")].filter((part) => part.trim()).join("\n"));
	return { agentId, id, kind: "question", canAnswer, details: [{ title: readable(text(question, "header")) || "Question", text: words }], questionId, choices };
}

const isDetached = (item: unknown) => (isItem(item) && item.detached === true) || (items(item, "questions").length > 0 && items(item, "questions").every((question) => isItem(question) && question.detached === true));

/** The answer of GET /v1/agents/:agentId/pending. The requests that stop the agent come first. */
export function parsePending(agentId: string, data: unknown): Request[] {
	if (!isItem(data)) throw new Error("unknown format");
	const prompts = items(data, "prompts");
	return [
		...items(data, "approvals").map((item) => approval(agentId, item)),
		...prompts.filter((item) => !isDetached(item)).map((item) => prompt(agentId, item)),
		...items(data, "browserTakeovers").map((item): Request => ({ agentId, id: idOf(item), kind: "browser", canAnswer: false, details: [], questionId: "", choices: [] })),
		...prompts.filter(isDetached).map((item) => prompt(agentId, item)),
	];
}

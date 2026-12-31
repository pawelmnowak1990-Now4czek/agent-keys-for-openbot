// The settings of one agent key. The plugin keeps everything. This page only shows it and sends the choice.
const shapes = ["capsule", "cloud", "diamond", "triangle", "circle", "square", "hexagon", "pentagon", "pebble", "squircle"];
const colours = ["violet", "green", "orange", "blue", "red", "pink", "turquoise", "amber"];
const problems = {
	offline: 'No connection. Start OpenBot, and turn on "Local scripts" in the settings of each agent that you want on a key.',
	"no-answer": "OpenBot does not answer. Quit it and start it again.",
	"old-openbot": "Update OpenBot to 0.96.6 or newer, then quit it and start it again.",
	"no-agents": 'No agents. In OpenBot, open the settings of an agent and turn on "Local scripts".',
};
const find = (id) => document.getElementById(id);
let send = () => {};

function show({ agents, agentId, chosen, problem, press, talk, canTalk, room, canBeReal }) {
	const agent = agents.find((item) => item.id === agentId);
	find("agent").replaceChildren(
		...agents.map(({ id, name, access, viewOnly }) => new Option(!access && !problem ? `${name} (no access)` : viewOnly ? `${name} (view only)` : name, id, false, id === agentId)),
	);
	if (!agent) find("agent").prepend(new Option(agentId ? "Unknown agent" : "No agent", "", true, true));
	find("press").value = press;
	find("press").disabled = find("talk").disabled = !agent;
	find("talk").checked = talk && canTalk;
	find("talk").disabled ||= !canTalk || agent.viewOnly;
	find("hint").textContent = [
		press === "page" && !room && 'A page needs at least 3 keys of this plugin on the deck. Add "Room for a page" keys.',
		press === "page" && room && "The page uses all keys of this plugin that you see on the deck. The first key goes back.",
		!canTalk && "The voice needs macOS 26 and a Mac with an Apple processor.",
		agent?.viewOnly && '"Local scripts" of this agent is on "View only": the key shows its state. For the voice and answers, set it to "Full" in OpenBot.',
		talk && canTalk && !agent?.viewOnly && "Your words go to the agent 3 seconds after you let the key go. The first time, a speech model of 475 MB comes from the internet.",
	].filter(Boolean).join(" ");
	const [shape, colour] = (agent?.character || "capsule-violet").split("-");
	const pictures = (names, character, isNow) =>
		names.map((name) => {
			const button = document.createElement("button");
			const image = new Image();
			image.src = `../imgs/avatars/${character(name)}.png`;
			image.alt = "";
			button.type = "button";
			button.title = name === "squircle" ? "cushion" : name;
			button.setAttribute("aria-label", button.title);
			button.setAttribute("aria-pressed", String(Boolean(agent?.character) && isNow(name)));
			button.disabled = !agent;
			button.onclick = () => send({ character: character(name) });
			button.append(image);
			return button;
		});
	find("shapes").replaceChildren(...pictures(shapes, (name) => `${name}-${colour}`, (name) => name === shape));
	find("colours").replaceChildren(...pictures(colours, (name) => `${shape}-${name}`, (name) => name === colour));
	find("automatic").setAttribute("aria-pressed", String(Boolean(agent) && !chosen));
	find("automatic").disabled = !agent;
	find("automatic").textContent = canBeReal ? "As in OpenBot" : "Automatic";
	const same = agents.find((item) => item.id !== agentId && item.character && item.character === agent?.character);
	find("note").textContent =
		problems[problem] ??
		(same ? `${same.name} has this character too.` : 'An agent is missing? Turn on "Local scripts" in its settings in OpenBot.');
}

find("agent").onchange = (event) => event.target.value && send({ agentId: event.target.value });
find("press").onchange = (event) => send({ press: event.target.value });
find("talk").onchange = (event) => send({ talk: event.target.checked });
find("automatic").onclick = () => send({ character: null });

// Stream Deck calls this function when the page is ready.
window.connectElgatoStreamDeckSocket = (port, uuid, event, _info, actionInfo) => {
	const { action } = JSON.parse(actionInfo);
	const socket = new WebSocket(`ws://127.0.0.1:${port}`);
	send = (payload) => socket.send(JSON.stringify({ event: "sendToPlugin", action, context: uuid, payload }));
	socket.onopen = () => {
		socket.send(JSON.stringify({ event, uuid }));
		send({ show: true });
	};
	socket.onmessage = ({ data }) => {
		const message = JSON.parse(data);
		if (message.event === "sendToPropertyInspector") show(message.payload);
	};
};

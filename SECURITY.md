# Security

This page is about the plugin for the Logitech MX Creative Keypad. What the plugin for Stream Deck does is in [streamdeck/SECURITY.md](streamdeck/SECURITY.md). A report works the same for both.

## What the plugin does on your Mac

- **Reads** two OpenBot files, `url` and `token`, in `~/Library/Application Support/OpenBot/automation`, and its own file (below).
- **Saves** one file (the voice adds more, see below), `~/Library/Application Support/AgentKeys/agents.json`: the ids, names and avatars of your agents, whether you chose the avatar, which key place each agent has, and when the plugin last saw the agent. Only your user can read the file. The Logi Plugin Service also keeps a log of the plugin. The plugin does not write agent names or the token to it.
- **Connects** only to OpenBot on the same computer. It checks that the address is local before it uses the token, and it does not use a proxy or follow redirects.
- **Asks** OpenBot for the list of agents, `GET /v1/agents`: every 2 seconds while an agent key is on the keypad, every 5 seconds while OpenBot does not answer, and else every 30 seconds.
- **Asks** for the avatar of an agent, `GET /v1/agents/<id>/avatar`, from OpenBot 0.97 on: only when it is new or changed. It saves the pictures in `~/Library/Application Support/AgentKeys/avatars`, so that a key keeps its face while OpenBot is off. Only your user can read them.
- **Asks** what one agent waits for, `GET /v1/agents/<id>/pending`: every 2 seconds while the keypad shows the page of this agent. From version 0.9 on also while this agent waits for you and its key or the key "Who waits" is on the keypad: these keys show only the kind of the request, for example "Approval". While "Who waits" is on the keypad, the plugin also asks the other agents with "Full" access, because a question can stay open after an agent went on: at most 6 agents every 2 seconds, and each one again after 20 seconds or later, or sooner while it has an open question or OpenBot did not answer. The Logi service does not say when a key leaves the keypad, so the questions go on for up to 90 seconds after that. On the page, the text of the request is on the keys, so people near your desk can read it. The plugin does not save it and does not write it to the log.
- **Sends** the answer to such a request, and only when you press it: `POST .../approvals/<id>/respond` or `POST .../prompts/<id>/answer`.
- **Starts** the macOS tool `open`, and only when you press a key, to show OpenBot or a chat, or to start the microphone helper (below).

## If you use the voice

None of this happens before you hold the "Talk" key on the page of an agent for the first time.

- **Listens** while you hold the key, for at most one minute. A small app in the package, `AgentKeysVoice.app`, does this, because the Logi Plugin Service may not use the microphone. macOS asks you first. The helper checks who talks to it. In version 0.6.0 it accepts only the Logi Plugin Service signed by Logitech; later versions also accept what the Stream Deck app started, because the plugin for Stream Deck uses the same helper. Another plugin inside these programs could use it too, so install only plugins that you trust. It ends 10 minutes after you last used it.
- **Turns the speech into text on your Mac.** The sound does not leave the computer. The helper saves no sound and no text, and the plugin does not write the text to its log. The log has how loud a recording was and the kind of the microphone, for example "bluetooth".
- **Downloads** a speech model once, about 475 MB, from `huggingface.co`, to `~/Library/Application Support/AgentKeys/speech`. The version is fixed, and the helper checks that the content is the right one. This is the only time that anything here uses the internet.
- **Sends** the text to the agent of this page or key, `POST /v1/agents/<id>/messages`, 3 seconds after it shows, or at once when you press "Send now" on the page. Until then "Clear" stops it, and so does leaving the page: the text goes only while the keypad shows it. On the main page, a press on the key of the same agent stops it; a press on another key does not. A long text does not fit on the keys and ends with "…" there, but the agent gets all of it.
- **Saves** an empty file, `voice.on`, after the voice worked once. From then on you can also hold the key of an agent on the main page and talk. Delete the file and restart the Logi Plugin Service to turn this off.

## What it does not do

- It does not approve or answer anything by itself. There is an answer key only when all words of the request are on the page. When only the choices of a question are too long, a press on a choice shows all its words and sends nothing, and a second key, "Send", sends it. A new request takes no press in its first second, an old key does not answer a new request, and one press sends one answer.
- It does not send messages to an agent, except the words you say to it (above), and does not change its settings.
- If you do not put the "Agents" key, the "Who waits" key or a key from "Agents with a page" on your keypad, and never used the voice, it only reads. After the voice worked once, holding the key of an agent on the main page also sends your words to this agent.
- It does not read your chats, the OpenBot database, the folders of your agents or your list of processes.
- It does not send anything about you to the internet. There is no telemetry and no update check.
- It does not need administrator rights.

The token that OpenBot gives to local programs can do more than this plugin uses: whoever has it can write to your agents and approve their requests. **Never share the files `url`, `token` or `headers`.** If you did, quit OpenBot and start it again: it makes a new token at each start.

## Check a download

The page of each release has the SHA-256 of its package. Compare it with `shasum -a 256 <file>` in the Terminal. The microphone helper is signed with my Developer ID (Pawel Nowak, 63N6N6N8KZ) and checked by Apple. You can see that with `spctl -a -t exec -vv <path of AgentKeysVoice.app>`: a package is a normal zip file.

## Report a security problem

Please do not open a public issue. On the page of this repository on GitHub, open the security tab ("Security and quality") and select **Report a vulnerability**. Only I see the report.

Tell me the version of the plugin, what can go wrong, and how to repeat it. Leave out your token. This is a project made after work, so I cannot promise a time for the answer. Only the newest version gets fixes.

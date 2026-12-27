# Security

This page is about the plugin for the Logitech MX Creative Keypad. What the plugin for Stream Deck does is in [streamdeck/SECURITY.md](streamdeck/SECURITY.md). A report works the same for both.

## What the plugin does on your Mac

- **Reads** two OpenBot files, `url` and `token`, in `~/Library/Application Support/OpenBot/automation`, and its own file (below).
- **Saves** one file, `~/Library/Application Support/AgentKeys/agents.json`: the ids, names and avatars of your agents, whether you chose the avatar, which key place each agent has, and when the plugin last saw the agent. Only your user can read the file. The Logi Plugin Service also keeps a log of the plugin. The plugin does not write agent names or the token to it.
- **Connects** only to OpenBot on the same computer. It checks that the address is local before it uses the token, and it does not use a proxy or follow redirects.
- **Asks** OpenBot for the list of agents, `GET /v1/agents`: every 2 seconds while an agent key is on the keypad, every 5 seconds while OpenBot does not answer, and else every 30 seconds.
- **Asks** what one agent waits for, `GET /v1/agents/<id>/pending`: only while you have the page of this agent open on the keypad, every 2 seconds. The text of the request is on the keys, so people near your desk can read it. The plugin does not save it and does not write it to the log.
- **Sends** the answer to such a request, and only when you press it: `POST .../approvals/<id>/respond` or `POST .../prompts/<id>/answer`.
- **Starts** one program, the macOS tool `open`, and only when you press a key, to show OpenBot or a chat.

## What it does not do

- It does not approve or answer anything by itself. There is an answer key only when all words of the request are on the page. A new request takes no press in its first second, an old key does not answer a new request, and one press sends one answer.
- It does not send messages to an agent and does not change its settings.
- If you do not put the "Agents" key or a key from "Agents with a page" on your keypad, it only reads.
- It does not read your chats, the OpenBot database, the folders of your agents or your list of processes.
- It does not send anything to the internet. There is no telemetry and no update check.
- It does not need administrator rights.

The token that OpenBot gives to local programs can do more than this plugin uses: whoever has it can write to your agents and approve their requests. **Never share the files `url`, `token` or `headers`.** If you did, quit OpenBot and start it again: it makes a new token at each start.

## Report a security problem

Please do not open a public issue. On the page of this repository on GitHub, open the security tab ("Security and quality") and select **Report a vulnerability**. Only I see the report.

Tell me the version of the plugin, what can go wrong, and how to repeat it. Leave out your token. This is a project made after work, so I cannot promise a time for the answer. Only the newest version gets fixes.

# Security

## What the plugin does on your Mac

- **Reads** two OpenBot files, `url` and `token`, in `~/Library/Application Support/OpenBot/automation`.
- **Saves** the ids, names and avatars of your agents, whether you chose the avatar, and when the plugin last saw the agent. The Stream Deck app keeps this in the settings of the plugin. Each key also saves the id of its agent. The plugin does not write agent names or the token to its log. The Stream Deck SDK writes there too: when a message from the Stream Deck app is broken, the log gets that message.
- **Connects** to OpenBot on the same computer, and to the Stream Deck app that started it. It checks that the address of OpenBot is local before it uses the token, and it does not follow redirects.
- **Sends** one kind of request to OpenBot, `GET /v1/agents`: every 2 seconds while a key is visible, every 5 seconds while something is wrong (no connection, no answer, no agents or an old OpenBot), and every 10 seconds while no key is visible.
- **Starts** one program, the macOS tool `open`, and only when you press a key, to show OpenBot or a chat.

## What it does not do

- It does not write to an agent, answer it or approve its requests.
- It does not read your chats, the OpenBot database or the folders of your agents.
- It does not send anything to the internet. There is no telemetry and no update check.

The token that OpenBot gives to local programs can do more than this plugin uses: whoever has it can write to your agents and approve their requests. **Never share the files `url`, `token` or `headers`.** If you did, quit OpenBot and start it again: it makes a new token at each start.

## Report a security problem

Please do not open a public issue. The steps are in the [security policy](../SECURITY.md#report-a-security-problem) of this repository.

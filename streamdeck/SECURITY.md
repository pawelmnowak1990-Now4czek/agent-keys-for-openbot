# Security

## What the plugin does on your Mac

- **Reads** two OpenBot files, `url` and `token`, in `~/Library/Application Support/OpenBot/automation`.
- **Saves** the ids, names and avatars of your agents, whether you chose the avatar, and when the plugin last saw the agent. The Stream Deck app keeps this in the settings of the plugin. Each key also saves the id of its agent. The plugin does not write agent names or the token to its log. The Stream Deck SDK writes there too: when a message from the Stream Deck app is broken, the log gets that message.
- **Connects** to OpenBot on the same computer, and to the Stream Deck app that started it. It checks that the address of OpenBot is local before it uses the token, and it does not follow redirects.
- **Asks** OpenBot for the list of agents, `GET /v1/agents`: every 2 seconds while a key is visible, every 5 seconds while something is wrong (no connection, no answer, no agents or an old OpenBot), and every 10 seconds while no key is visible.
- **Asks** for the avatar of an agent on your keys, `GET /v1/agents/<id>/avatar`, from OpenBot 0.97 on: after a start and when it changed. The plugin does not save the picture.
- **Asks** what one agent waits for, `GET /v1/agents/<id>/pending`: only while the page of this agent is on your keys, every 2 seconds. People near your desk can read the request on the keys. The plugin does not save it and does not write it to the log.
- **Sends** the answer to such a request, and only when you press it: `POST .../approvals/<id>/respond` or `POST .../prompts/<id>/answer`.
- **Starts** the macOS tool `open`, and only when you press a key, to show OpenBot or a chat, or to start the microphone app (below).

## If you use the voice

None of this happens before you hold a key with "Hold the key to talk", or the "Talk" key on a page.

- **Listens** while you hold the key, for at most one minute. A small app in the plugin, `AgentKeysVoice.app`, does this. macOS asks you first. The app works only for the Logi Plugin Service and for programs that the Stream Deck app started, and checks their signatures. Another plugin that you install in the Stream Deck app is such a program too, so it could listen through this app. Install only plugins that you trust.
- **Turns the speech into text on your Mac.** The sound does not leave the computer. No sound and no text is saved or written to the log.
- **Downloads** a speech model once, about 475 MB, from `huggingface.co`, to `~/Library/Application Support/AgentKeys/speech`. The version is fixed, and the app checks that the content is the right one. This is the only time that anything here uses the internet.
- **Sends** the text to the agent of this key or page, `POST /v1/agents/<id>/messages`, 3 seconds after it shows, or at once when you press "Send now" on the page. A press on the key of the agent, or on "Clear", stops it, and so does another page of the deck.

## What it does not do

- It does not approve or answer anything by itself. There is an answer key only when all words of the request are on the keys. A new request takes no press in its first second, an old key does not answer a new request, and one press sends one answer.
- With the settings of a new key it only reads. You turn on the page and the voice for each key.
- It does not change the settings of an agent.
- It does not read your chats, the OpenBot database or the folders of your agents.
- It does not send anything about you to the internet. There is no telemetry and no update check.

The token that OpenBot gives to local programs can do more than this plugin uses: whoever has it can write to your agents and approve their requests. **Never share the files `url`, `token` or `headers`.** If you did, quit OpenBot and start it again: it makes a new token at each start.

## Report a security problem

Please do not open a public issue. The steps are in the [security policy](../SECURITY.md#report-a-security-problem) of this repository.

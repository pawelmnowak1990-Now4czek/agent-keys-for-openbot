# Agent Keys for OpenBot

One key for each of your [OpenBot](https://github.com/openbot-hub/openbot) agents on a Logitech MX Creative Keypad. See who works and who waits for you. Press a key to open the chat with that agent.

Unofficial. Not a product of OpenBot or Logitech. **Not released yet:** version 0.2.1 works on a real keypad, tested on one Mac with one agent. The avatars and the "Avatars" key are new in 0.3.0 and are not tested on a keypad yet.

![Nine keys with agents](docs/preview/keypad-116-x3.png)

## What a key shows

| Band | Meaning |
|---|---|
| blue, three moving dots | the agent works |
| amber, "Your turn" | the agent waits for your approval, your answer or a step in the browser |
| dark, "12m" | the agent ended its work 12 minutes ago, and the plugin saw it end |
| dark, "Ready" | the agent does nothing now; the plugin has not seen it work yet |
| grey, "Queued" | a message waits for the agent |
| grey or red, other words | something is wrong: no connection with OpenBot, OpenBot is too old, or "Local scripts" is off for this agent |

The same problem is described in Logi Options+, with what to do. There is also a "Show OpenBot" key. The texts are in English and Polish; the plugin uses the language of Options+.

## Avatars

Each agent gets its own character from a queue of 80, 10 shapes in 8 colours. It keeps that character, also after a restart or an update. From agent 81 on, the key shows initials.

**The character can be different from the one in OpenBot.** OpenBot does not give the avatar of an agent to other programs yet, so the plugin cannot know it.

You can choose the character yourself. Drag the "Avatars" key from the "OpenBot" group to your keypad and press it:

1. Press an agent.
2. Press a shape. There are two pages.
3. Press a colour. A name above the colour means that this agent already has the character. You can still take it: then both have the same one.

The key changes at once and the agents show again, so you can choose for the next one. The first key of each page goes one step back. From the list of agents it closes the folder. "Automatic" gives the agent a free character from the queue.

![Choosing a shape](docs/preview/folder-2-shapes-en.png)

An agent that OpenBot does not list for 30 days loses its place and its character.

## What you need

- MX Creative Keypad with Logi Options+ (Logi Plugin Service 6.4 or newer)
- a Mac with an Apple processor (M1 or newer)
- OpenBot 0.96.6 or newer
- "Local scripts" turned on in OpenBot, in the settings of each agent that you want on a key

**"Local scripts" is a broad permission.** With it, any program that runs as you on this computer can write to the agent, answer its questions and approve its requests. Agent Keys does not do that, but other programs could. Turn it on only for the agents that you want on a key.

## Install

The package has no signature from Logitech, so Options+ warns you and asks you to approve it. The buttons can have other names in your language.

1. **Open Options+ first and keep its window open.** While it is closed, opening the package does nothing and shows no message. Sign in to your Logitech account there: plugins do not work without it.
2. Open the downloaded `.lplug4` file. If macOS asks, let LogiPluginService read the Downloads folder. **Then switch to the Options+ window yourself.** It does not come to the front, so the next step can wait behind other windows.
3. In Options+ you see a safety warning. Select the box that says that you understand the risk, then select Install.
4. **"Done" is not the end.** The plugin is installed but not loaded. In the panel on the right, select the button that approves and loads the plugin.
5. Drag an agent from the "Agents" group to a key.

**Update:** there are no automatic updates. Open Options+, open the new `.lplug4` file, go back to Options+ and do steps 3 and 4 again. The approval is for one version of the package, so you must approve each update.

If macOS asks which app opens the file: we saw this once, with two users signed in on the same Mac. Sign the other user out and try again.

## What the plugin does on your Mac

- **Reads two OpenBot files:** `url` and `token` in `~/Library/Application Support/OpenBot/automation`. No other OpenBot files, no chats, no database.
- **Connects only to OpenBot on the same computer.** It checks the address first, and does not use a proxy or follow redirects. The token never goes to another computer or to a log.
- **Only reads.** It sends one request, `GET /v1/agents`, every 2 seconds while an agent key is on the keypad. It never writes to an agent and never approves anything.
- **Starts one macOS tool,** `open`, when you press a key, to show OpenBot. It does not look at your processes.
- **Saves one file:** the ids, names and avatars of your agents, and when it last saw them, in `~/Library/Application Support/AgentKeys/agents.json`, so that the keys keep their names and avatars.
- **No telemetry.**

## Known limits

- The avatars are not the ones from your OpenBot. There is a request for that: [issue 39470](https://github.com/openbot-hub/openbot/issues/39470). It is open, so we do not promise when or if this changes.
- OpenBot deletes its connection files when it stops and also when no agent has "Local scripts". The plugin cannot see the difference, so both show "Offline".
- A key cannot draw emoji next to letters, so they are left out of the name on the key.

## Build

You need the .NET 10 SDK, LogiPluginTool (`dotnet tool install --global LogiPluginTool`) and Node.js for the tests.

```bash
dotnet test tests/AgentKeys.Tests.csproj
tools/pack.sh                    # builds and verifies out/AgentKeys_<version>.lplug4
dotnet run --project tools/preview -- out/bin/AgentKeysPlugin/release/AgentKeysPlugin.dll . docs/preview
```

Set `AGENT_KEYS_OUT` to put the results in another folder. A build never installs the plugin and never reloads the Logi Plugin Service.

- `src/Core`: all logic, without Logi
- `src/Plugin`: the two actions, the "Avatars" folder, the drawing and the package files
- `assets/avatars`: the characters (not MIT, see below)
- `tests`: tests on `tools/mock-openbot.mjs`, a stand-in for OpenBot
- `tools/preview`: runs the real actions outside the Logi service and draws the pictures in `docs/preview`

## License

The code is under the [MIT license](LICENSE). **The avatars are not:** they come from OpenBot and are used with permission, see [assets/avatars/README.md](assets/avatars/README.md). Other software: [THIRD-PARTY.md](THIRD-PARTY.md).

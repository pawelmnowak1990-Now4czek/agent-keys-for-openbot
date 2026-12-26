# Agent Keys for OpenBot

One key for each of your [OpenBot](https://github.com/openbot-hub/openbot) agents on a Logitech MX Creative Keypad. See who works and who waits for you. Press a key to open the chat with that agent.

Unofficial. Not a product of OpenBot or Logitech. **Not released yet:** version 0.2.0 works on a real keypad, tested on one Mac with one agent. Version 0.2.1 changes only the letters on the band and one message, and is not tested on a keypad yet.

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
- **Saves one file:** the ids and names of your agents in `~/Library/Application Support/AgentKeys/agents.json`, so that the keys keep their names while OpenBot is off.
- **No telemetry.**

## Known limits

- Avatars are initials for now. OpenBot does not give the avatar of an agent to other programs yet ([issue 39470](https://github.com/openbot-hub/openbot/issues/39470)).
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
- `src/Plugin`: the two actions, the drawing and the package files
- `tests`: tests on `tools/mock-openbot.mjs`, a stand-in for OpenBot
- `tools/preview`: runs the real actions outside the Logi service and draws the pictures in `docs/preview`

## License

[MIT](LICENSE). Other software: [THIRD-PARTY.md](THIRD-PARTY.md).

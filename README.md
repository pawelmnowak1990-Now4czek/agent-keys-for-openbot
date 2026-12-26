# Agent Keys

One key for each of your [OpenBot](https://github.com/openbot-hub/openbot) agents on a Logitech MX Creative Keypad. See who works and who waits for you. Press a key to open the chat with that agent.

Unofficial. Not a product of OpenBot or Logitech. **Not released yet:** version 0.1.0 has not been tested on a real keypad.

![Nine keys with agents](docs/preview/keypad-116-x3.png)

## What a key shows

| Band | Meaning |
|---|---|
| blue, three moving dots | the agent works |
| amber, "Your turn" | the agent waits for your approval, your answer or a step in the browser |
| dark, "12m" | the agent stopped working 12 minutes ago, and the plugin saw it stop |
| dark, "Not waiting" | nothing waits for you; the plugin has not seen this agent work yet |
| grey or red | something is wrong: OpenBot is off, does not answer or is too old, or "Local scripts" is off for this agent |

The same problem is described in Logi Options+, with what to do. There is also a "Show OpenBot" key. The texts are in English and Polish; the plugin uses the language of Options+.

## What you need

- MX Creative Keypad with Logi Options+ (Logi Plugin Service 6.4 or newer)
- a Mac with an Apple processor (M1 or newer)
- OpenBot 0.96.2 or newer
- "Local scripts" turned on in OpenBot, in the settings of each agent that you want on a key

**"Local scripts" is a broad permission.** With it, any program that runs as you on this computer can write to the agent, answer its questions and approve its requests. Agent Keys does not do that, but other programs could. Turn it on only for the agents that you want on a key.

## What the plugin does on your Mac

- **Reads two OpenBot files:** `url` and `token` in `~/Library/Application Support/OpenBot/automation`. No other OpenBot files, no chats, no database.
- **Connects only to OpenBot on the same computer.** It checks the address first, and does not use a proxy or follow redirects. The token never goes to another computer or to a log.
- **Only reads.** It sends `GET /v1/agents` and `GET /v1/agents/<id>/pending`. It never writes to an agent and never approves anything.
- **Runs four macOS tools** as the normal user: `pgrep` and `lsof` (which agents work), `lsappinfo` (is OpenBot running, which version), `open` (show OpenBot).
- **Saves one file:** the ids and names of your agents in `~/Library/Application Support/AgentKeys/agents.json`, so that the keys keep their names while OpenBot is off.
- **No telemetry.**

## Known limits

- OpenBot has no official way to say that an agent works. The plugin looks for the programs that OpenBot runs in the agent's folder. An update of OpenBot can break this, and an agent that runs in another way may never show the dots.
- Avatars are initials for now.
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

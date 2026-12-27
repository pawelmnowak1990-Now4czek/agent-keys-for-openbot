# Agent Keys for OpenBot, on Stream Deck (beta)

Your [OpenBot](https://github.com/openbot-hub/openbot) agents on the keys of an Elgato Stream Deck. Each key shows one agent. You see who works and who waits for you, and one press opens the chat with that agent.

There is also a version for the [Logitech MX Creative Keypad](../README.md).

<img src="docs/keys.png" width="404" alt="Five keys with agents and the Show OpenBot key">

Free. The code is open source. Unofficial: not a product of OpenBot or Elgato.

**This is a beta.** I tested it on one Mac with Apple silicon, with one agent, on Stream Deck Mobile (the app for the phone). Nobody has tried it on a real Stream Deck yet. The picture above is drawn by the plugin's own code, it is not a photo.

## What you need

- A Mac. Windows does not work.
- The Stream Deck app 7.1 or newer, with a Stream Deck or with [Stream Deck Mobile](https://apps.apple.com/app/id1440014184). The free version of Stream Deck Mobile is enough.
- OpenBot 0.96.6 or newer. If you just updated OpenBot, quit it and start it again.
- **OpenBot on the same Mac as the Stream Deck app.** Agents on a remote server, in a virtual machine or on another computer do not show.
- "Local scripts" turned on in OpenBot, in the settings of each agent that you want on a key

**"Local scripts" is a broad permission.** With it, any program that runs as you on this computer can write to the agent, answer its questions and approve its requests. Agent Keys does not do that, but other programs could. Turn it on only for the agents that you want on a key.

## Install

1. Start the Stream Deck app.
2. Download the `.streamDeckPlugin` file from the [Stream Deck release](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/releases/tag/streamdeck-v0.1.1), open it and confirm.
3. Drag "Agent" from the "Agent Keys for OpenBot" group to a key. Each new key takes the next agent.

To update, open the new file in the same way. Your keys stay.

## What a key shows

| Band | Meaning |
|---|---|
| blue, three moving dots | the agent works |
| amber, "Your turn" | the agent waits for your approval, your answer or a step in the browser |
| dark, "12m" | the agent ended its work 12 minutes ago, and the plugin saw it end |
| dark, "Ready" | the agent does nothing now; the plugin has not seen it work yet |
| grey, "Queued" | a message waits for the agent |
| grey or red, other words | something is wrong: no connection with OpenBot, OpenBot is too old, or "Local scripts" is off for this agent |

There is a "Show OpenBot" key too. The texts are in English.

## Choose agents and avatars

Select a key in the Stream Deck app. Below the keys you can choose the agent, and the shape and colour of its character. "Automatic" gives the agent the first free character. An agent that OpenBot does not list for 30 days loses its character.

<img src="docs/settings.png" width="380" alt="The settings of a key">

**The character can be different from the one in OpenBot.** OpenBot does not give the avatar of an agent to other programs yet: [issue 39470](https://github.com/openbot-hub/openbot/issues/39470).

## Known limits

- Not tested yet: a real Stream Deck, and many agents at the same time outside of the automatic tests.
- OpenBot deletes its connection files when it stops and also when no agent has "Local scripts". The plugin cannot see the difference, so both show "Offline".
- Emoji are left out of the name on the key.

## Privacy

The plugin reads two small OpenBot files, talks only to OpenBot and the Stream Deck app on the same Mac, never writes to an agent and has no telemetry. [SECURITY.md](SECURITY.md) has the full list.

## Build

You need Node.js 24 or newer.

```bash
cd streamdeck
npm install
node build.mjs
CHROME=<path of a headless Chrome> node --test test/*.test.mjs
npx streamdeck pack com.pawelnowakecommerce.agent-keys-openbot.sdPlugin
```

A build never installs the plugin. The tests use stand-ins for the Stream Deck app and OpenBot. Without `CHROME`, the test of the settings does not run.

## Author

Paweł Nowak, https://pawelnowakecommerce.com, pawel.m.nowak1990@gmail.com

For a bug, please [open an issue](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/issues/new/choose) instead of sending an email.

## License

The code is under the [MIT license](LICENSE). **The avatars are not:** they come from OpenBot, are under a noncommercial license and are used with permission. See [THIRD-PARTY.md](THIRD-PARTY.md).

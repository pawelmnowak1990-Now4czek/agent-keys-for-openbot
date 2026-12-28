# Agent Keys for OpenBot, on Stream Deck (beta)

Your [OpenBot](https://github.com/openbot-hub/openbot) agents on the keys of an Elgato Stream Deck. Each key shows one agent.

- **Talk to one agent.** Hold its key and say what you want, like an intercom. You can mix languages, and the sound never leaves your Mac. [How it works](#talk-to-an-agent)
- **Approve and answer from the keys.** Your keys become the page of one agent, with "Approve", "Decline" or a key for each choice. [How it works](#the-page-of-an-agent)
- **See who works and who waits for you**, without looking at the screen. One press opens the chat with that agent.
- **Give each agent its own face**, from 80 fluffy characters. [Choose agents and avatars](#choose-agents-and-avatars)

The voice and the page are options, and you turn them on for each key. Without them, the plugin only reads, and one press opens the chat.

There is also a version for the [Logitech MX Creative Keypad](../README.md). [Watch the video](https://cdn.jsdelivr.net/gh/pawelmnowak1990-Now4czek/agent-keys-for-openbot@main/docs/agent-keys-video.mp4): it is an animation and shows mostly that keypad.

<img src="docs/keys.png" width="404" alt="Five keys with agents and the Show OpenBot key">

Free. The code is open source. Unofficial: not a product of OpenBot or Elgato.

**This is a beta.** I tested it on one Mac with Apple silicon, on Stream Deck Mobile (the app for the phone) with Stream Deck 8.0: the keys of agents, the page, answers and the voice. Nobody has tried it on a real Stream Deck yet. The picture above is drawn by the plugin's own code, it is not a photo.

## What you need

- A Mac. Windows does not work.
- The Stream Deck app 7.1 or newer, with a Stream Deck or with [Stream Deck Mobile](https://apps.apple.com/app/id1440014184). The free version of Stream Deck Mobile is enough.
- OpenBot 0.96.6 or newer. If you just updated OpenBot, quit it and start it again.
- **OpenBot on the same Mac as the Stream Deck app.** Agents on a remote server, in a virtual machine or on another computer do not show.
- "Local scripts" turned on in OpenBot, in the settings of each agent that you want on a key
- only for the voice: macOS 26 or newer, a Mac with an Apple processor, and about 500 MB of free space

**"Local scripts" is a broad permission.** With it, any program that runs as you on this computer can write to the agent, answer its questions and approve its requests. Agent Keys sends only the answers that you press and the words that you say, but other programs could do more. Turn it on only for the agents that you want on a key.

## Install

1. Start the Stream Deck app.
2. Download the `.streamDeckPlugin` file from the [Stream Deck release](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/releases/tag/streamdeck-v0.2.1), open it and confirm.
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

## The page of an agent

<img src="docs/page.png" width="420" alt="The page of an agent that asks for an approval, on six keys">

Select a key in the Stream Deck app and set "A press" to "Opens a page on these keys".

**The page has no place of its own.** For a moment it takes all keys of this plugin that you see on the deck. The first key goes back, and then your agents are there again. So it needs no second profile, and it works with each size.

- **You need at least 3 keys of this plugin** on the same page of the deck, better 6. You have fewer agents? Fill the rest with "Room for a page" keys. They are empty until a page needs them. Keys of other plugins stay as they are.
- **An approval** shows the command or the change, the folder and the reason. Then "Approve" and "Decline".
- **A question** shows the question, and each choice is a key.
- **You can answer with a key only when the whole request is on the keys.** If not, the page sends you to the chat. More keys show more. A new request takes no press in its first second, and one press sends one answer.
- A page that nobody uses for a minute closes, except when the agent waits for you.

## Talk to an agent

Select a key and turn on "Hold the key to talk". On the page of an agent there is a "Talk" key too.

1. **The first time takes longer.** macOS asks for the microphone, for an app with the name "Agent Keys Voice". Allow it. Then hold the key again: the speech model comes from the internet once, about 475 MB, and the key shows the percent.
2. Hold the key until it shows "Listening", talk, and let it go. You can talk for up to one minute.
3. Read your words. They go to this agent after 3 seconds. A press stops them, and so does another page of the deck.

A short press still does what it did before. The model knows 25 European languages, finds the language itself, and copes with English words in between. It makes mistakes, so read before the 3 seconds are over. A long text ends with "…" on the key, but the agent gets all of it. After an update or a restart of the Mac, the first "Wait" can take half a minute.

You also use Agent Keys on a Logitech keypad? Both share the speech model and the permission for the microphone.

## Choose agents and avatars

Select a key in the Stream Deck app. Below the keys you can choose the agent, and the shape and colour of its character. "Automatic" gives the agent the first free character. An agent that OpenBot does not list for 30 days loses its character.

<img src="docs/settings.png" width="380" alt="The settings of a key">

**The character can be different from the one in OpenBot.** OpenBot does not give the avatar of an agent to other programs yet: [issue 39470](https://github.com/openbot-hub/openbot/issues/39470).

## Known limits

- Not tested yet: a real Stream Deck, and many agents at the same time outside of the automatic tests.
- OpenBot does not tell other programs what an agent writes in its chat, so the page cannot show that.
- Some requests can be answered only in OpenBot, for example a password or a step in the browser.
- OpenBot deletes its connection files when it stops and also when no agent has "Local scripts". The plugin cannot see the difference, so both show "Offline".
- Emoji are left out of the name on the key.

## Privacy

The plugin reads two small OpenBot files, talks only to OpenBot and the Stream Deck app on the same Mac, and has no telemetry. It sends something to an agent only when you press an answer or talk. If you use the voice, it gets a speech model from the internet once; your voice does not leave the Mac. [SECURITY.md](SECURITY.md) has the full list.

## Build

You need Node.js 24 or newer.

```bash
cd streamdeck
npm install
node build.mjs
../tools/build-voice.sh com.pawelnowakecommerce.agent-keys-openbot.sdPlugin/bin   # the voice, needs the Swift tools
CHROME=<path of a headless Chrome> node --test test/*.test.mjs
npx streamdeck pack com.pawelnowakecommerce.agent-keys-openbot.sdPlugin
```

A build never installs the plugin. The tests use stand-ins for the Stream Deck app and OpenBot. Without `CHROME`, the test of the settings does not run.

## Author

Paweł Nowak, https://pawelnowakecommerce.com, pawel.m.nowak1990@gmail.com

For a bug, please [open an issue](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/issues/new/choose) instead of sending an email.

## License

The code is under the [MIT license](LICENSE). **The avatars are not:** they come from OpenBot, are under a noncommercial license and are used with permission. See [THIRD-PARTY.md](THIRD-PARTY.md).

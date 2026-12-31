# Agent Keys for OpenBot, on Stream Deck (beta)

[OpenBot](https://github.com/openbot-hub/openbot) runs AI agents on your Mac. This free plugin puts each agent on its own key of an Elgato Stream Deck, or of Stream Deck Mobile on your phone.

**[Download version 0.4.0](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/releases/tag/streamdeck-v0.4.0)**: open "Assets" and take the `.streamDeckPlugin` file. You have a Logitech MX Creative Keypad? Then you need [the other version](../README.md). [Watch the video](https://cdn.jsdelivr.net/gh/pawelmnowak1990-Now4czek/agent-keys-for-openbot@main/docs/agent-keys-video.mp4): it is an animation and shows mostly that keypad.

<img src="docs/page.png" width="420" alt="Six keys: back, the command, the folder and the reason, Approve and Decline">

- **Talk to one agent.** Hold its key and say what you want, like an intercom. You can mix languages, and the sound never leaves your Mac. [How it works](#talk-to-an-agent)
- **Approve and answer with a key.** Your keys become the page of one agent, with "Approve", "Decline" or a key for each choice. [How it works](#the-page-of-an-agent)
- **See who works and who waits for you.** One press opens the chat with that agent. [What a key shows](#what-a-key-shows)
- **Give each agent its own face**, from 80 fluffy characters. [Choose agents and avatars](#choose-agents-and-avatars)

**Only for Mac.** Free, open source and unofficial: not a product of OpenBot or Elgato.

**This is a beta.** I tested it on one Mac with Apple silicon, on Stream Deck Mobile with Stream Deck 8.0. Nobody has told me yet that it works on a real Stream Deck. You have one? Please [tell me](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/issues/new/choose) if it does.

## What you need

- A Mac. Windows does not work.
- The Stream Deck app 7.1 or newer, with a Stream Deck or with [Stream Deck Mobile](https://apps.apple.com/app/id1440014184). The free version of Stream Deck Mobile is enough.
- OpenBot 0.96.6 or newer. If you just updated OpenBot, quit it and start it again.
- **OpenBot on the same Mac as the Stream Deck app.** Agents on a remote server, in a virtual machine or on another computer do not show.
- "Local scripts" turned on in OpenBot for each agent that you want on a key: step 1 of [Install](#install)
- only for the voice: a microphone, macOS 26 or newer, a Mac with an Apple processor, and about 500 MB of free space

**"Local scripts" is a broad permission.** With it, any program that runs as you on this computer can write to the agent, answer its questions and approve its requests. Agent Keys sends only the answers that you press and the words that you say, but other programs could do more. Turn it on only for the agents that you want on a key.

**Do you want only the state of an agent?** From OpenBot 0.98 on, "Local scripts" has three levels. With "View only" the key shows the state, also "Your turn", and a press opens the chat. No program can write to this agent or approve something. So there are no answers from the keys and no voice: these need "Full".

## Install

1. **In OpenBot, open the settings of an agent, select "Permissions" and turn on "Local scripts".** It is off at first, and it is a separate switch for each agent: only the agents where it is on show in the plugin. You use OpenBot on two Macs? Turn it on on each Mac.
2. Start the Stream Deck app.
3. Download the `.streamDeckPlugin` file from the [Stream Deck release](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/releases/tag/streamdeck-v0.4.0), open it and confirm.
4. In the list on the right, find "Agent Keys for OpenBot". Drag "Agent" to a key. Each new key takes the next agent.

A press now opens the chat. **The page and the voice are off** until you turn them on for a key: do the next part.

To update, open the new file in the same way. Your keys stay.

## Turn on the page and the voice

<img src="docs/settings.png" width="380" alt="The settings of a key: agent, what a press does, hold to talk, shape and colour">

1. Drag "Room for a page" to some empty keys next to your agent. With at least 3 keys of this plugin a page can open, with 6 it is comfortable.
2. Select the key of your agent. Below the keys, set "A press" to **"Opens a page on these keys"** and turn on **"Hold the key to talk"**.
3. Press the key. The page of the agent opens. The first key goes back.
4. Hold the key of the agent. macOS asks if "Agent Keys Voice" may use the microphone. Allow it.
5. Hold it again. Now the speech model comes from the internet, about 475 MB, only this one time. Wait until the percent is gone.
6. Hold the key, wait for "Listening", say something and let go. Read your words. After 3 seconds they go to the agent. A press stops them.

## What a key shows

<img src="docs/keys.png" width="404" alt="Five keys with agents in different states, and the Show OpenBot key">

The strip at the bottom of a key tells you what the agent does:

| Strip | Meaning |
|---|---|
| blue, three moving dots | the agent works |
| amber, "Your turn" | the agent waits for your approval, your answer or a step in the browser |
| dark, "12m" | the agent ended its work 12 minutes ago, and the plugin saw it end |
| dark, "Ready" | the agent does nothing now; the plugin has not seen it work yet |
| grey, "Queued" | a message waits for the agent |
| grey or red, other words | something is wrong, see [below](#something-does-not-work) |

There is a "Show OpenBot" key too. The texts are in English.

## The page of an agent

**The page has no place of its own.** While it is open, it takes all keys of this plugin that you see on the deck. The first key goes back, and then your agents are there again. So it needs no second profile, and it works with each size.

- **You need at least 3 keys of this plugin** on the same page of the deck, better 6. You have fewer agents? Fill the rest with "Room for a page" keys. They are empty until a page needs them. Keys of other plugins stay as they are.
- **An approval** shows the command or the change, the folder and the reason. Then "Approve" and "Decline".
- **A question** shows the question, and each choice is a key.
- **You can answer with a key only when the whole request is on the keys.** If not, the page sends you to the chat. More keys show more. A new request takes no press in its first second, and one press sends one answer.
- A page that nobody uses for a minute closes, except when the agent waits for you.

## Talk to an agent

There are two ways: hold the key of an agent, when "Hold the key to talk" is on, or hold "Talk" on its page. A short press still does what it did before.

- Talk when the key shows "Listening", for up to one minute. "Wait" means that your speech becomes text, and "Clear? 3" counts the seconds until your words go.
- Your words go to the agent 3 seconds after you let the key go. A press stops them, and so does another page of the deck.
- **You are sure?** On the page of an agent, the microphone key turns to "Send now" a moment after your words show. A short press sends them at once, and a hold records again. This needs at least 5 keys of this plugin. On the key of an agent, a press always stops the words.
- **Languages:** the model knows 25 European languages, finds the language itself, and copes with English words in between. It makes mistakes, so read before the 3 seconds are over.
- **Long text:** when it does not fit, it ends with "…" on the key. The agent gets all of it.
- **"Wait" takes long?** After an update or a restart of the Mac, the first time can take half a minute.
- The answer of the agent is in the chat, not on the keys.

You also use Agent Keys on a Logitech keypad? Both share the speech model and the permission for the microphone.

## Choose agents and avatars

**From OpenBot 0.97 on, each key shows the avatar that the agent has in OpenBot.** When you change it there, the key changes too.

Select a key in the Stream Deck app. Below the keys you can choose the agent, and also another character: a shape and a colour. "As in OpenBot" takes that choice away. With an older OpenBot that button is called "Automatic" and gives the agent the first free character. An agent that OpenBot does not list for 30 days loses its character.

## Something does not work

| The key shows | What to do |
|---|---|
| "Offline" | Start OpenBot. Is it on? Then turn on "Local scripts" for at least one agent. |
| "No access" | Turn on "Local scripts" for this agent: its settings in OpenBot, Permissions. |
| "No agents" | The same: no agent has "Local scripts" yet. |
| "No answer" | Quit OpenBot and start it again. |
| "Update app" | Update OpenBot to 0.96.6 or newer, then quit it and start it again. |
| "See Mac" | macOS asks for the microphone. Look at the screen of your Mac. |
| "Allow the microphone in the Mac settings" | macOS settings, Privacy & Security, Microphone: turn on "Agent Keys Voice". |
| "No microphone. Connect one or choose it in Sound" | Your Mac has none, or none is chosen. A Mac mini, a Mac Studio and a Mac Pro have no microphone of their own. Connect one, or a headset, and choose it in the macOS settings, Sound, Input. An iPhone near the Mac can be the microphone too. |
| "Microphone was slow. Talk when you see Listening" | You let the key go before the microphone was on. AirPods and other Bluetooth microphones can need some seconds. Wait for "Listening". A USB microphone is faster. |
| "The microphone did not start" | Hold the key again. If it stays, choose another microphone in the macOS settings, Sound, Input. |
| "Could not download the speech model" | Check the internet and the free space, then hold the key again. |

**You see only some of your agents?** The others do not have "Local scripts" yet. Turn it on in the settings of each one, see step 1 of [Install](#install). They show after some seconds, without a restart.

**A press opens the chat, not the page?** There are fewer than 3 keys of this plugin on this page of the deck. Add "Room for a page" keys.

None of this helps? [Report a bug](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/issues/new/choose), and never paste the OpenBot files `url`, `token` or `headers`.

## Uninstall

1. Remove the plugin in the settings of the Stream Deck app. I have not tested this step yet.
2. You used the voice? Delete the folder `~/Library/Application Support/AgentKeys`. It has the speech model, about 475 MB. If you also use Agent Keys on a Logitech keypad, keep it.
3. If you turned on "Local scripts" only for Agent Keys, turn it off in the settings of your agents in OpenBot.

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

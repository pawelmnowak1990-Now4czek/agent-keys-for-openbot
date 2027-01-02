# Agent Keys for OpenBot (beta)

[OpenBot](https://github.com/openbot-hub/openbot) runs AI agents on your Mac. This free plugin puts each agent on its own key of a Logitech MX Creative Keypad or an Elgato Stream Deck.

<a href="https://cdn.jsdelivr.net/gh/pawelmnowak1990-Now4czek/agent-keys-for-openbot@main/docs/agent-keys-video.mp4"><img src="docs/agent-keys-video.jpg" width="720" alt="Watch the video, 34 seconds: hold a key, talk to one agent, approve and answer from the keypad"></a>

The video is an animation, 34 seconds with sound. The characters are from OpenBot, see [THIRD-PARTY.md](THIRD-PARTY.md).

<img src="docs/voice.png" width="620" alt="Three steps: hold the key and talk, let go and read your words, after 3 seconds the agent has them">

**[Download](#download)** · [Install](#install) · [Your first voice message](#your-first-voice-message)

- **Talk to one agent.** Hold its key and say what you want, like an intercom. You can mix languages, and the sound never leaves your Mac.
- **Approve and answer with a key.** The keys show what the agent asks, with "Approve", "Decline" or a key for each choice.
- **See who works and who waits for you.** New on the Logitech keypad: [one key for all agents that wait](#who-waits-for-me), how long an agent works, and answers with a long description.
- **Each key shows the avatar from your OpenBot.** You can also choose one of 80 fluffy characters.

## Download

| You have | Download | Instructions |
|---|---|---|
| Logitech MX Creative Keypad | [Agent Keys 0.9.5](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/releases/tag/v0.9.5), the `.lplug4` file | this page |
| Elgato Stream Deck, or Stream Deck Mobile on your phone | [Agent Keys 0.4.0](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/releases/tag/streamdeck-v0.4.0), the `.streamDeckPlugin` file | [the Stream Deck page](streamdeck/README.md) |

On the download page, open "Assets" and take that file. You do not need "Source code".

**Only for Mac.** Free, open source and unofficial: not a product of OpenBot, Logitech or Elgato. It is a beta, and I tested it on one Mac.

**The rest of this page is about the Logitech keypad:** [install](#install) · [your first voice message](#your-first-voice-message) · [the two kinds of keys](#two-kinds-of-agent-keys) · [who waits for me](#who-waits-for-me) · [the page of an agent](#the-page-of-an-agent) · [talk](#talk-to-an-agent) · [avatars](#choose-avatars) · [something does not work](#something-does-not-work)

<img src="docs/keypad.png" width="560" alt="Eight keys with the character, the name and the state of one agent each, and the key Who waits with the number 2 and two small characters">

This is a drawing, not a photo. The real keys have fewer pixels.

## What you need

- Logitech MX Creative Keypad and Logi Options+ (with Logi Plugin Service 6.4 or newer)
- a Mac with an Apple processor (M1 or newer). Intel Macs and Windows do not work.
- OpenBot 0.96.6 or newer. If you just updated OpenBot, quit it and start it again.
- **OpenBot on the same Mac as the keypad.** Agents on a remote server, in a virtual machine or on another computer do not show.
- "Local scripts" turned on in OpenBot for each agent that you want on a key: step 1 of [Install](#install)
- only for the voice: a microphone, macOS 26 or newer and about 500 MB of free space

**"Local scripts" is a broad permission.** With it, any program that runs as you on this computer can write to the agent, answer its questions and approve its requests. Agent Keys sends only the answers that you press and the words that you [say](#talk-to-an-agent), but other programs could do more. Turn it on only for the agents that you want on a key.

**Do you want only the state of an agent?** From OpenBot 0.98 on, "Local scripts" has three levels. With "View only" the key shows the state, also "Your turn", and a press opens the chat. No program can write to this agent or approve something. So there are no answers from the keys and no voice: these need "Full".

## Install

The package has no signature from Logitech, so Options+ warns you and asks you to approve it. The buttons can have other names in your language.

1. **In OpenBot, open the settings of an agent, select "Permissions" and turn on "Local scripts".** It is off at first, and it is a separate switch for each agent: only the agents where it is on show in the plugin. You use OpenBot on two Macs? Turn it on on each Mac.
2. **Open Options+ and keep its window open.** While it is closed, opening the package does nothing and shows no message. Sign in to your Logitech account there: I had to sign in before plugins worked.
3. Download the `.lplug4` file from the [Logitech release](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/releases/tag/v0.9.5) and open it. If macOS asks, let LogiPluginService read the Downloads folder. **Then switch to the Options+ window yourself.** It does not come to the front, so the next step can wait behind other windows.
4. In Options+ you see a safety warning. Select the box that says that you understand the risk, then select Install.
5. **"Done" is not the end.** The plugin is installed but not loaded. In the panel on the right, select the button that approves and loads the plugin.
6. In the list of actions, find "Agent Keys for OpenBot". Drag an agent from the group **"Agents with a page"** to a key. There you can use everything, and the voice starts there. The other group, "Agents", is for keys that only open the chat: see [the two kinds of keys](#two-kinds-of-agent-keys).

If macOS asks which app opens the file: I saw this once, with two users signed in on the same Mac. Sign the other user out and try again.

## Your first voice message

1. Press the key of the agent. Its page opens on the keypad.
2. Hold "Talk" in the bottom right corner. macOS asks if "Agent Keys Voice" may use the microphone. Allow it.
3. Hold "Talk" again. Now the speech model comes from the internet, about 475 MB, only this one time. Wait until the percent is gone and the key shows "Talk".
4. Hold "Talk", wait for "Listening", say something and let go.
5. Read your words on the keys. After 3 seconds they go to the agent. You are sure? Press the microphone, now "Send now", and they go at once. "Clear" stops them. The answer is in the chat: press "Open chat".

## Two kinds of agent keys

<img src="docs/two-keys.png" width="720" alt="A key from the group Agents opens the chat, a key from the group Agents with a page opens a page on the keypad">

| | "Agents" | "Agents with a page" |
|---|---|---|
| The key shows | the state of the agent | the same, with a white mark at the top |
| A press opens | the chat in OpenBot | a page on the keypad |
| You answer | in OpenBot | with a key, or in OpenBot |
| You talk | hold the key. This works after your first voice message from a page. | hold "Talk" on the page |
| Sends something to an agent | never, except your voice | only the answer that you press, and your voice |
| Number of agents | up to 500 | up to 16 |

- **You choose for each agent**, and you can put both kinds on the keypad.
- **You had an older version?** Your keys did not change. They are the ones from "Agents" and still open the chat. For the page, drag the agent again, from "Agents with a page".
- **One key for all agents:** the "Agents" key in the "OpenBot" group opens the list of agents, and then the page of one. Use it when you have many agents and few keys.
- The group "Free places for agents" has the places that no agent uses yet. You do not need it.

## What a key shows

The strip at the bottom of a key tells you what the agent does:

| Strip | Meaning |
|---|---|
| blue, moving dots and "14 min" | the agent works, and for how long |
| amber, "Approval" | the agent wants to do something and waits for your yes or no |
| amber, "Question" | the agent waits for your answer |
| amber, "Browser" | the agent needs you in its browser |
| amber, "Your turn" | the agent waits for you, but OpenBot does not say what for. An agent with "View only" always shows this. |
| dark, "12m" | the agent ended its work 12 minutes ago, and the plugin saw it end |
| dark, "Ready" | the agent does nothing now; the plugin has not seen it work yet |
| grey, "Queued" | a message waits for the agent |
| grey or red, other words | something is wrong, see [below](#something-does-not-work) |

A white circle with "+2" in the corner means that two messages wait for the agent.

There is a "Show OpenBot" key too. The texts are in English and Polish; the plugin uses the language of Options+.

## Who waits for me?

<img src="docs/who-waits.png" width="620" alt="The key in three states: nobody waits, one agent waits for an approval, two agents wait">

Drag **"Who waits"** from the "OpenBot" group to your keypad. One key watches all agents that the plugin can see:

| The key shows | A press |
|---|---|
| a green mark, "Nobody waits" and "of 3 agents" | opens a list of all agents with their state |
| one agent and what it waits for | opens [the page of this agent](#the-page-of-an-agent) with what it asks. When you cannot answer there, for example with "View only", the page sends you to the chat. |
| a number and "Waiting" | opens a list of only these agents. First come the agents that stand still, then those with an open question, and in each group the one that the plugin saw first. Press one to open its page. |
| a grey cross, for example "Offline" | opens the list, where you can show OpenBot |

- **"Nobody waits" is only about the agents that the plugin sees.** The small number tells you how many. For the others, turn on "Local scripts" in OpenBot. "View only" is enough to see that an agent stands still, but not for an open question, see below.
- **An open question counts too.** After about 10 minutes without an answer, OpenBot stops waiting for most questions: the agent goes on, and the question stays open. The key still shows this agent. With "View only" the plugin cannot see such a question, so "Nobody waits" does not include it.
- "Checking" means that the plugin has not asked each agent yet. "No data" means that OpenBot did not answer for one of them.
- This key itself sends nothing to an agent. On the page of an agent, only the answer that you press and your voice go to it.

## The page of an agent

<img src="docs/page.png" width="420" alt="The page of an agent that asks for an approval">

The first key closes the page; Logitech puts it there. "Open chat" opens the chat in OpenBot. The other keys depend on what the agent does:

- **An approval** shows the command or the change, the folder and the reason. Then "Approve" and "Decline".
- **A question** shows the question, and each choice is a key. When a description is too long for its key, the keys of this question say "Answer 1 …": a press shows all words of that choice and sends nothing. Then press "Send" or "Back".
- **An agent that works** shows for how long, how many messages wait and how many routines it has.

**You can answer with a key only when all words that you agree to are on the keys.** Is a request too long, does it need more than one choice, or does it have emoji or letters that a key cannot draw and that can matter? Then there is no answer key and the page sends you to the chat. A new request takes no press in its first second, and one press sends one answer.

## Talk to an agent

**This is an option.** If you never use it, nothing changes and nothing is downloaded.

There are two ways:

- **On the page of an agent:** hold "Talk" in the bottom right corner. A moment after your words show, the same key turns to "Send now": a short press sends them at once, and a hold records again. "Clear" stops your words, and so does leaving the page. When a long question needs all keys, "Talk" is not there.
- **On a key from "Agents":** hold the key itself. This works after your [first voice message](#your-first-voice-message) from a page. A short press still opens the chat, now when you let the key go. While your words wait, a press on the same key stops them. A press on another key does not.

You can talk for up to one minute at a time. The key tells you what goes on:

| The key shows | Meaning |
|---|---|
| "See Mac" | macOS asks for the microphone, only the first time |
| "Loading 40%" | the speech model comes from the internet, only the first time |
| "Listening" | talk now |
| "Wait" | your speech becomes text |
| your words, and "Clear? 3" or "Sends in 3 s" | read them; after 3 seconds they go |
| "Send now", on the microphone key of a page | a short press sends your words at once |
| "Sent" | OpenBot has your message |

- **Languages:** the model knows 25 European languages and finds the language itself. I use it in Polish with English words in between. It makes mistakes, for example "komit" for "commit", so read before the 3 seconds are over.
- **Long text:** when it does not fit on the keys, it ends with "…" there. The agent gets all of it.
- **Your voice stays on your Mac.** The speech becomes text there. No sound is saved.
- **"Wait" takes long?** After an update or a restart of the Mac, the first time can take half a minute.
- The answer of the agent is in the chat, not on the keypad.
- **Turn it off for the keys from "Agents":** delete the file `voice.on` in `~/Library/Application Support/AgentKeys`, then restart the Mac. It comes back when you use "Talk" on a page again. To take away the microphone, open the macOS settings, Privacy & Security, Microphone, and turn off "Agent Keys Voice".

## Choose avatars

**From OpenBot 0.97 on, each key shows the avatar that the agent has in OpenBot.** When you change it there, the key changes too.

With an older OpenBot, each agent gets its own character from a set of 80, 10 shapes in 8 colours. It keeps that character, also after a restart or an update. From agent 81 on, the key shows initials.

You can also choose one of these characters yourself, for example when two agents look alike. Your choice stays, also with OpenBot 0.97. Drag the "Avatars" key from the "OpenBot" group to your keypad and press it:

1. Press an agent.
2. Press a shape. There are two pages.
3. Press a colour. A name above the colour means that this agent already has the character. You can still take it: then both have the same one.

The key changes at once and the agents show again, so you can choose for the next one. The "Back" key goes one step back. On the list of agents, the arrow key closes the folder. "As in OpenBot" takes your choice away. With an older OpenBot that key is called "Automatic" and gives the agent a free character.

<img src="docs/choose-shape.png" width="560" alt="Choosing a shape, the first of two pages">

An agent that OpenBot does not list for 30 days loses its place and its character.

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
| "Could not download the speech model" | Check the internet and the free space, then hold the key again. |
| "Microphone was slow. Talk when you see Listening" | You let the key go before the microphone was on. AirPods and other Bluetooth microphones can need some seconds. Wait for "Listening". A USB microphone is faster. |
| "The microphone did not start" | Hold the key again. If it stays, choose another microphone in the macOS settings, Sound, Input. |
| "The microphone is silent. Check it in Sound" | The microphone is muted, or it is another one than you think. Choose another one in the macOS settings, Sound, Input, and look if the level there moves when you talk. With AirPods: put them back in the case for a moment and connect them again. |
| "I heard nothing" | Check which microphone your Mac uses: macOS settings, Sound, Input. |

- **You see only some of your agents?** The others do not have "Local scripts" yet. Turn it on in the settings of each one, see step 1 of [Install](#install). They show after about half a minute, without a restart.
- **The plugin is not in the list of actions?** Do step 5 of [Install](#install): it must be approved and loaded.
- **Opening the file does nothing?** Open Options+ first, then open the file again.

None of this helps? [Report a bug](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/issues/new/choose).

## Update

There are no automatic updates. Open Options+, open the new `.lplug4` file, go back to Options+ and do steps 4 and 5 again. The approval is for one version of the package, so you must approve each update. Your keys stay.

## Uninstall

1. In Options+, find Agent Keys for OpenBot in the list of installed plugins and uninstall it. I have not tested this step yet. If you cannot find it, please [open an issue](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/issues).
2. Delete the folder `~/Library/Application Support/AgentKeys`. It has the names and avatars of your agents, and the speech model if you used the voice.
3. If you turned on "Local scripts" only for Agent Keys, turn it off in the settings of your agents in OpenBot.

## Known limits

- The avatars from your OpenBot need OpenBot 0.97 or newer.
- OpenBot deletes its connection files when it stops and also when no agent has "Local scripts". The plugin cannot see the difference, so both show "Offline".
- A key cannot draw emoji next to letters, so they are left out of the name on the key.
- Not tested yet: many agents on a real keypad, sleep, and a keypad that you disconnect and connect again.
- OpenBot does not tell other programs what an agent writes or does in its chat, so the page cannot show that.
- Some requests can be answered only in OpenBot, for example a password or a step in the browser.

## Privacy

The plugin reads two small OpenBot files, talks only to OpenBot on the same Mac and has no telemetry. It sends something to an agent only when you press an answer or talk. If you use the voice, it gets a speech model from the internet once; your voice does not leave the Mac. [SECURITY.md](SECURITY.md) has the full list and tells you how to report a security problem in private.

## Help

This is a project made after work, so I help when I can, without a promise of time. [Report a bug](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/issues/new/choose) and never paste the OpenBot files `url`, `token` or `headers`.

## Build

You need the .NET 10 SDK, LogiPluginTool (`dotnet tool install --global LogiPluginTool`) and Node.js for the tests. The voice also needs macOS 26 and Swift 6.2 or newer, from Xcode or its command line tools. To check a release, start with its tag, for example `git checkout v0.9.5`: the `main` branch can be newer.

```bash
dotnet test tests/AgentKeys.Tests.csproj
tools/pack.sh                    # builds and verifies out/AgentKeys_<version>.lplug4
dotnet run --project tools/preview -- out/bin/AgentKeysPlugin/release/AgentKeysPlugin.dll . docs/preview
```

Set `AGENT_KEYS_OUT` to put the results in another folder. A build never installs the plugin and never reloads the Logi Plugin Service. The small app for the voice in your own build has only a local signature. The one in a release is signed by me and checked by Apple.

- `src/Core`: all logic, without Logi
- `src/Voice`: the small app that listens, in Swift. Without the Swift tools the package has no voice.
- `src/Plugin`: the two actions, the "Agents" and "Avatars" folders, the 16 keys that open the page of one agent, the drawing and the package files
- `assets/avatars`: the characters (not MIT, see below)
- `tests`: tests on `tools/mock-openbot.mjs`, a stand-in for OpenBot
- `tools/preview`: runs the real actions outside the Logi service and draws the pictures in `docs/preview`
- `streamdeck`: the version for Stream Deck, a separate plugin with its own code

## Author

Paweł Nowak, https://pawelnowakecommerce.com, pawel.m.nowak1990@gmail.com

For a bug, please open an issue instead of sending an email.

## License

The code is under the [MIT license](LICENSE). **The avatars are not:** they come from OpenBot, are under a noncommercial license and are used with permission, see [assets/avatars/README.md](assets/avatars/README.md). Other software: [THIRD-PARTY.md](THIRD-PARTY.md).

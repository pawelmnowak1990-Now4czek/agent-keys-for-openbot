# Agent Keys for OpenBot (beta)

Your [OpenBot](https://github.com/openbot-hub/openbot) agents on the keys of a Logitech MX Creative Keypad. Each key shows one agent.

<a href="https://cdn.jsdelivr.net/gh/pawelmnowak1990-Now4czek/agent-keys-for-openbot@main/docs/agent-keys-video.mp4"><img src="docs/agent-keys-video.jpg" width="720" alt="Watch the video, 34 seconds: hold a key, talk to one agent, approve and answer from the keypad"></a>

The video is an animation, 34 seconds with sound. The characters are from OpenBot, see [THIRD-PARTY.md](THIRD-PARTY.md).

- **Talk to one agent.** Hold its key and say what you want, like an intercom. You can mix languages, and the sound never leaves your Mac. [How it works](#talk-to-an-agent)
- **Approve and answer from the keypad.** A page on the keys shows what the agent asks, with "Approve", "Decline" or a key for each choice. [How it works](#the-page-of-an-agent)
- **See who works and who waits for you**, without looking at the screen. One press opens the chat with that agent.
- **Give each agent its own face**, from 80 fluffy characters. [Choose avatars](#choose-avatars)

The voice and the answers are options. Without them, the plugin only reads, and one press opens the chat.

<img src="docs/voice.png" width="560" alt="Hold and talk, let go and read, after 3 seconds it is sent">

**You have an Elgato Stream Deck?** There is a [version for Stream Deck](streamdeck/README.md). The rest of this page is about the Logitech keypad.

<img src="docs/keypad.png" width="560" alt="Nine keys with agents">

Free. The code is open source. Unofficial: not a product of OpenBot or Logitech.

**This is a beta.** I tested it on one Mac, with one agent on a real keypad: both kinds of agent keys, an answer to a question, a real approval, the voice, and the "Avatars" key. The picture above is a drawing in high resolution, not a photo. The real keys have fewer pixels.

## What you need

- Logitech MX Creative Keypad and Logi Options+ (with Logi Plugin Service 6.4 or newer)
- a Mac with an Apple processor (M1 or newer). Intel Macs and Windows do not work.
- OpenBot 0.96.6 or newer. If you just updated OpenBot, quit it and start it again.
- **OpenBot on the same Mac as the keypad.** Agents on a remote server, in a virtual machine or on another computer do not show.
- "Local scripts" turned on in OpenBot, in the settings of each agent that you want on a key
- only for the voice: macOS 26 or newer and about 500 MB of free space

**"Local scripts" is a broad permission.** With it, any program that runs as you on this computer can write to the agent, answer its questions and approve its requests. Agent Keys sends only the answers that you press and the words that you [say](#talk-to-an-agent), but other programs could do more. Turn it on only for the agents that you want on a key.

## Install

The package has no signature from Logitech, so Options+ warns you and asks you to approve it. The buttons can have other names in your language.

1. **Open Options+ first and keep its window open.** While it is closed, opening the package does nothing and shows no message. Sign in to your Logitech account there: I had to sign in before plugins worked.
2. Download the `.lplug4` file from the [Logitech release](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/releases/tag/v0.6.0) and open it. If macOS asks, let LogiPluginService read the Downloads folder. **Then switch to the Options+ window yourself.** It does not come to the front, so the next step can wait behind other windows.
3. In Options+ you see a safety warning. Select the box that says that you understand the risk, then select Install.
4. **"Done" is not the end.** The plugin is installed but not loaded. In the panel on the right, select the button that approves and loads the plugin.
5. Drag an agent to a key. It is in two groups, and the group decides what a press does: see the next part.

If macOS asks which app opens the file: I saw this once, with two users signed in on the same Mac. Sign the other user out and try again.

## Two kinds of agent keys

<img src="docs/two-keys.png" width="720" alt="A key from the group Agents opens the chat, a key from the group Agents with a page opens a page on the keypad">

| | "Agents" | "Agents with a page" |
|---|---|---|
| Since | the first version | version 0.4 |
| The key shows | the state of the agent | the same, with a white mark at the top |
| A press opens | the chat in OpenBot | a page on the keypad |
| You answer | in OpenBot | with a key, or in OpenBot |
| You talk | hold the key, after you used the voice once on a page | hold "Talk" on the page |
| Sends something to an agent | never, except your voice | only the answer that you press, and your voice |
| Number of agents | up to 500 | up to 16 |

- **You choose for each agent**, and you can put both kinds on the keypad.
- **You had an older version?** Your keys did not change. They are the ones from "Agents" and still open the chat. For the page, drag the agent again, from "Agents with a page".
- **One key for all agents:** the "Agents" key in the "OpenBot" group opens the list of agents, and then the page of one. Use it when you have many agents and few keys.
- The group "Free places for agents" has the places that no agent uses yet. You do not need it.

## What a key shows

| Band | Meaning |
|---|---|
| blue, three moving dots | the agent works |
| amber, "Your turn" | the agent waits for your approval, your answer or a step in the browser |
| dark, "12m" | the agent ended its work 12 minutes ago, and the plugin saw it end |
| dark, "Ready" | the agent does nothing now; the plugin has not seen it work yet |
| grey, "Queued" | a message waits for the agent |
| grey or red, other words | something is wrong: no connection with OpenBot, OpenBot is too old, or "Local scripts" is off for this agent |

When something is wrong, Options+ also tells you what to do. There is a "Show OpenBot" key too. The texts are in English and Polish; the plugin uses the language of Options+.

## The page of an agent

<img src="docs/page.png" width="420" alt="The page of an agent that asks for an approval">

The first key closes the page; Logitech puts it there. "Open chat" opens the chat in OpenBot. The other keys depend on what the agent does:

- **An approval** shows the command or the change, the folder and the reason. Then "Approve" and "Decline".
- **A question** shows the question, and each choice is a key.
- **An agent that works** shows for how long, how many messages wait and how many routines it has.

**You can answer with a key only when the whole request is on the keys.** When it is too long, has letters that a key cannot draw, or needs more than one choice, there is no answer key and the page sends you to the chat. A new request takes no press in its first second, and one press sends one answer.

## Talk to an agent

**This is an option.** If you never use it, nothing changes and nothing is downloaded.

1. Open the page of an agent and hold "Talk", the key in the bottom right corner. It is there when the page has room for it.
2. **The first time takes longer.** macOS asks for the microphone, for an app with the name "Agent Keys Voice". Allow it. Then hold the key again: the speech model comes from the internet once, about 475 MB, and the key shows the percent. When "Talk" is back, you can use it.
3. Hold the key, talk, and let it go. You can talk for up to one minute.
4. Read your words. They go to this agent after 3 seconds. "Clear" stops them, and so does leaving the page.

**From then on you can also hold a key from "Agents"** on the main page and talk to that agent. A short press still opens the chat, now when you let the key go. While your words wait, a press on the same key stops them. A press on another key does not.

- **Languages:** the model knows 25 European languages and finds the language itself. I use it in Polish with English words in between. It makes mistakes, for example "komit" for "commit", so read before the 3 seconds are over.
- **Long text:** when it does not fit on the keys, it ends with "…" there. The agent gets all of it.
- **Your voice stays on your Mac.** The speech becomes text there. No sound is saved.
- After an update or a restart of the Mac, the first "Wait" can take half a minute.
- The answer of the agent is in the chat, not on the keypad.
- To turn it off, see [SECURITY.md](SECURITY.md#if-you-use-the-voice).

## Choose avatars

Each agent gets its own character from a set of 80, 10 shapes in 8 colours. It keeps that character, also after a restart or an update. From agent 81 on, the key shows initials.

**The character can be different from the one in OpenBot.** OpenBot does not give the avatar of an agent to other programs yet, so the plugin cannot know it.

You can choose the character yourself. Drag the "Avatars" key from the "OpenBot" group to your keypad and press it:

1. Press an agent.
2. Press a shape. There are two pages.
3. Press a colour. A name above the colour means that this agent already has the character. You can still take it: then both have the same one.

The key changes at once and the agents show again, so you can choose for the next one. The "Back" key goes one step back. On the list of agents, the arrow key closes the folder. "Automatic" gives the agent a free character from the queue.

<img src="docs/choose-shape.png" width="560" alt="Choosing a shape, the first of two pages">

An agent that OpenBot does not list for 30 days loses its place and its character.

## Update

There are no automatic updates. Open Options+, open the new `.lplug4` file, go back to Options+ and do steps 3 and 4 again. The approval is for one version of the package, so you must approve each update. Your keys stay.

## Uninstall

1. In Options+, find Agent Keys for OpenBot in the list of installed plugins and uninstall it. I have not tested this step yet. If you cannot find it, please [open an issue](https://github.com/pawelmnowak1990-Now4czek/agent-keys-for-openbot/issues).
2. Delete the folder `~/Library/Application Support/AgentKeys`. It has the names and avatars of your agents, and the speech model if you used the voice.
3. If you turned on "Local scripts" only for Agent Keys, turn it off in the settings of your agents in OpenBot.

## Known limits

- The avatars are not the ones from your OpenBot. There is a request for that: [issue 39470](https://github.com/openbot-hub/openbot/issues/39470). It is open, so I do not promise when or if this changes.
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

You need the .NET 10 SDK, LogiPluginTool (`dotnet tool install --global LogiPluginTool`) and Node.js for the tests.

```bash
dotnet test tests/AgentKeys.Tests.csproj
tools/pack.sh                    # builds and verifies out/AgentKeys_<version>.lplug4
dotnet run --project tools/preview -- out/bin/AgentKeysPlugin/release/AgentKeysPlugin.dll . docs/preview
```

Set `AGENT_KEYS_OUT` to put the results in another folder. A build never installs the plugin and never reloads the Logi Plugin Service.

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

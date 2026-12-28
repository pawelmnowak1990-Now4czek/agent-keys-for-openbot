# Third-party software and graphics in the package

**Avatars: not under the MIT license.** The bodies of the 80 characters are pictures from [OpenBot](https://github.com/openbot-hub/openbot), published in the package [@norbert_bodziony/bloub](https://www.npmjs.com/package/@norbert_bodziony/bloub) 0.9.0. Copyright 2026 Synthetify Labs spółka z ograniczoną odpowiedzialnością. License: [PolyForm Noncommercial 1.0.0](https://polyformproject.org/licenses/noncommercial/1.0.0). For a commercial license, contact licenses@openbot.run. Agent Keys for OpenBot is free and uses them with permission. Changes: coloured, made smaller, and the eyes are drawn again. They are in the folder `imgs/avatars`, and the plugin icon shows four of them.

| Software | License | Where |
|---|---|---|
| [Stream Deck SDK](https://github.com/elgatosf/streamdeck) (@elgato/streamdeck, @elgato/utils, @elgato/schemas, @streamdeck/core), Corsair Memory Inc. | MIT | `bin/plugin.js` |
| [ws](https://github.com/websockets/ws) | MIT | `bin/plugin.js` |
| [zod](https://github.com/colinhacks/zod) | MIT | `bin/plugin.js` |
| [resvg-wasm](https://github.com/thx/resvg-js) 2.6.2, not changed. The source is at the link. | [MPL-2.0](https://www.mozilla.org/en-US/MPL/2.0/) | `bin/resvg.wasm`, and its loader in `bin/plugin.js` |
| [FluidAudio](https://github.com/FluidInference/FluidAudio) 0.18.8, the speech recognition part, not changed. It contains [fastcluster](https://danifold.net/fastcluster.html). | Apache-2.0, BSD 2-Clause | `bin/AgentKeysVoice.app`, with both licenses in `Contents/Resources` |

Only if you use the voice, the speech model [Parakeet TDT 0.6b v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3) by NVIDIA, [changed for Core ML](https://huggingface.co/FluidInference/parakeet-tdt-0.6b-v3-coreml) by FluidInference, comes from the internet. License: [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). It is not in the package.

The full texts of the MIT licenses are in `LICENSES.txt`. There are no graphics from Elgato. The fonts on the keys are the ones of macOS and are not in the package.

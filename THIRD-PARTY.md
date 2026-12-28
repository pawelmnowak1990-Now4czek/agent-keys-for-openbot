# Third-party software and graphics

## In the package (`.lplug4`)

**Avatars: not under the MIT license.** The bodies of the 80 characters are pictures from [OpenBot](https://github.com/openbot-hub/openbot), published in the package [@norbert_bodziony/bloub](https://www.npmjs.com/package/@norbert_bodziony/bloub) 0.9.0. Copyright 2026 Synthetify Labs spółka z ograniczoną odpowiedzialnością. License: [PolyForm Noncommercial 1.0.0](https://polyformproject.org/licenses/noncommercial/1.0.0). For a commercial license, contact licenses@openbot.run. Agent Keys for OpenBot is free and uses them with permission. Changes: coloured, made smaller, and the eyes are drawn again. The MIT license of this repository does not cover them. In the repository they are in the folder `assets/avatars`, in the package they are inside `AgentKeysPlugin.dll`.

**The microphone helper.** `AgentKeysVoice.app` contains the speech recognition part of [FluidAudio](https://github.com/FluidInference/FluidAudio) 0.18.8, license Apache-2.0, unchanged. FluidAudio contains [fastcluster](https://danifold.net/fastcluster.html), license BSD 2-Clause. Both licenses are inside the app, in `Contents/Resources`.

There is no other software from others in the package. The code of `AgentKeysPlugin.dll` is built only from this repository (MIT). The plugin icon and the small action symbols are made by this repository. There are no graphics from Logitech.

At run time the plugin uses the .NET 10 runtime and `PluginApi.dll`. Both belong to the Logi Plugin Service on the user's computer and are not in the package.

## Comes from the internet, only if you use the voice

The speech model [Parakeet TDT 0.6b v3](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3) by NVIDIA, [changed for Core ML](https://huggingface.co/FluidInference/parakeet-tdt-0.6b-v3-coreml) by FluidInference. License: [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The helper gets it from Hugging Face once, about 475 MB. It is not in the package.

## In the video

`docs/agent-keys-video.mp4` and its picture show the characters of OpenBot, made again in 3D. The same license applies to them: [PolyForm Noncommercial 1.0.0](https://polyformproject.org/licenses/noncommercial/1.0.0), Copyright 2026 Synthetify Labs spółka z ograniczoną odpowiedzialnością. The MIT license of this repository does not cover the video. The words use the font [Figtree](https://github.com/erikdkennedy/figtree), SIL Open Font License 1.1. The music and the sounds are made for this video.

## Only to build and test (not in the package)

| Package | Version | License |
|---|---|---|
| LogiPluginApi | 6.4.2.3567 | [Logitech developer agreement](https://www.logitech.com/en-us/software/marketplace/developer-agreement.html) |
| SkiaSharp (comes with LogiPluginApi, used by `tools/preview`) | 2.88.8 | MIT |
| xunit | 2.* | Apache-2.0 |
| xunit.runner.visualstudio | 3.* | Apache-2.0 |
| Microsoft.NET.Test.Sdk | 17.* | MIT |

LogiPluginApi also names other packages as dependencies, for example YamlDotNet 16.3.0, which has a known vulnerability ([GHSA-r5w3-c3gf-w53h](https://github.com/advisories/GHSA-r5w3-c3gf-w53h)). They are used only while building. They are not in the package.

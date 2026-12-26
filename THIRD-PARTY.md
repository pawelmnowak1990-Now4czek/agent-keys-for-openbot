# Third-party software and graphics

## In the package (`.lplug4`)

**Avatars: not under the MIT license.** The 80 characters come from [OpenBot](https://github.com/openbot-hub/openbot) and belong to its author, Norbert Bodziony. They are used in Agent Keys for OpenBot with permission. The MIT license of this repository does not cover them. If you want to use them in another project, ask the author of OpenBot. In the repository they are in [assets/avatars](assets/avatars/README.md), in the package they are inside `AgentKeysPlugin.dll`. The eyes are drawn again for this plugin.

There is no other software from others in the package. The code of `AgentKeysPlugin.dll` is built only from this repository (MIT). The plugin icon and the small action symbols are made by this repository. There are no graphics from Logitech.

At run time the plugin uses the .NET 10 runtime and `PluginApi.dll`. Both belong to the Logi Plugin Service on the user's computer and are not in the package.

## Only to build and test (not in the package)

| Package | Version | License |
|---|---|---|
| LogiPluginApi | 6.4.2.3567 | [Logitech developer agreement](https://www.logitech.com/en-us/software/marketplace/developer-agreement.html) |
| SkiaSharp (comes with LogiPluginApi, used by `tools/preview`) | 2.88.8 | MIT |
| xunit | 2.* | Apache-2.0 |
| xunit.runner.visualstudio | 3.* | Apache-2.0 |
| Microsoft.NET.Test.Sdk | 17.* | MIT |

LogiPluginApi also names other packages as dependencies, for example YamlDotNet 16.3.0, which has a known vulnerability ([GHSA-r5w3-c3gf-w53h](https://github.com/advisories/GHSA-r5w3-c3gf-w53h)). They are used only while building. They are not in the package.

# Third-party software

## In the package (`.lplug4`)

None. The package has one program file, `AgentKeysPlugin.dll`, built only from the code in this repository (MIT). The icons are made by this repository too. There are no graphics from OpenBot or Logitech.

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

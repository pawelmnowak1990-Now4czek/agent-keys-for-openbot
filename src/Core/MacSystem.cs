#nullable enable
namespace AgentKeys.Core;

using System.Diagnostics;
using System.Runtime.InteropServices;

/// <summary>What the plugin asks macOS. The tests replace it.</summary>
public interface ISystem
{
    /// <summary>False on a Mac with an Intel processor.</summary>
    bool IsSupportedProcessor { get; }

    /// <summary>Shows OpenBot. With a link, OpenBot also opens that chat.</summary>
    void ShowOpenBot(string? link);

    /// <summary>Starts the microphone helper, which connects to this socket. As its own app, so it has its own permission.</summary>
    void StartVoice(string helper, string socket);

    /// <summary>The speech functions that the helper needs came with macOS 26.</summary>
    bool HasVoice { get; }
}

/// <summary>The only program that the plugin starts is <c>open</c>, a part of macOS, and only after a press on a key. It shows OpenBot or starts the microphone helper of the plugin.</summary>
public sealed class MacSystem : ISystem
{
    public const string OpenBotBundleId = "app.openbot.desktop";

    public bool IsSupportedProcessor => RuntimeInformation.OSArchitecture == Architecture.Arm64;

    public bool HasVoice => OperatingSystem.IsMacOSVersionAtLeast(26);

    public void StartVoice(string helper, string socket)
    {
        using var process = Process.Start(new ProcessStartInfo("/usr/bin/open", ["-g", "-n", "-a", helper, "--args", "--socket", socket]) { UseShellExecute = false });
    }

    public void ShowOpenBot(string? link)
    {
        string[] arguments = link is null ? ["-b", OpenBotBundleId] : ["-b", OpenBotBundleId, link];
        using var process = Process.Start(new ProcessStartInfo("/usr/bin/open", arguments) { UseShellExecute = false });
    }
}

#nullable enable
namespace AgentKeys.Core;

using System.Diagnostics;
using System.Text.RegularExpressions;

/// <summary>Is OpenBot running, and which version. Null means: not known.</summary>
public sealed record AppState(bool? Running, Version? Version);

/// <summary>What the plugin asks macOS. The tests replace it.</summary>
public interface ISystem
{
    /// <summary>False on a Mac with an Intel processor.</summary>
    bool IsSupportedProcessor { get; }

    AppState OpenBot();

    /// <summary>Working folders of the processes that OpenBot runs while an agent works. Null when macOS gave no answer.</summary>
    IReadOnlyCollection<string>? WorkingFolders();

    /// <summary>Shows OpenBot. With a link, OpenBot also opens that chat.</summary>
    void ShowOpenBot(string? link);
}

/// <summary>
/// Uses four tools that are part of macOS, as the normal user: <c>pgrep</c> and <c>lsof</c> (which agents work),
/// <c>lsappinfo</c> (is OpenBot running, its version) and <c>open</c> (show OpenBot).
/// </summary>
public sealed partial class MacSystem : ISystem
{
    public const string OpenBotBundleId = "app.openbot.desktop";

    public bool IsSupportedProcessor =>
        System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64;

    public AppState OpenBot() => ParseAppInfo(Run("/usr/bin/lsappinfo", "info", OpenBotBundleId));

    /// <summary>lsappinfo prints nothing for an application that is not running.</summary>
    public static AppState ParseAppInfo(string? output) =>
        output is null ? new AppState(null, null)
        : !output.Contains("pid =", StringComparison.Ordinal) ? new AppState(false, null)
        : new AppState(true, VersionText().Match(output) is { Success: true } match && Version.TryParse(match.Groups[1].Value, out var version) ? version : null);

    /// <summary>
    /// While an agent works, OpenBot runs a program from its provider-runtimes folder in the agent's folder.
    /// This reads the process list and the folder of each such process. It reads no files of the agent.
    /// </summary>
    public IReadOnlyCollection<string>? WorkingFolders()
    {
        var processes = Run("/usr/bin/pgrep", "-f", "OpenBot/provider-runtimes/");
        if (processes is null)
        {
            return null;
        }

        var ids = processes.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return ids.Length == 0 ? [] : ParseFolders(Run("/usr/sbin/lsof", "-w", "-a", "-p", string.Join(",", ids), "-d", "cwd", "-Fn"));
    }

    /// <summary>lsof -Fn prints one field on each line; the lines with a name start with "n".</summary>
    public static IReadOnlyCollection<string>? ParseFolders(string? output) =>
        output?.Split('\n').Where(line => line.StartsWith("n/", StringComparison.Ordinal)).Select(line => line[1..]).ToArray();

    public void ShowOpenBot(string? link)
    {
        string[] arguments = link is null ? ["-b", OpenBotBundleId] : ["-b", OpenBotBundleId, link];
        using var process = Process.Start(new ProcessStartInfo("/usr/bin/open", arguments) { UseShellExecute = false });
    }

    [GeneratedRegex(@"\bVersion=""(\d+(?:\.\d+){1,3})")]
    private static partial Regex VersionText();

    /// <summary>The output of a short command, or null when it did not start or did not end in 3 seconds.</summary>
    private static string? Run(string file, params string[] arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(file, arguments) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false })!;
            process.ErrorDataReceived += (_, _) => { };
            process.BeginErrorReadLine();
            var output = process.StandardOutput.ReadToEndAsync();
            if (!output.Wait(3000))
            {
                process.Kill();
                return null;
            }

            process.WaitForExit(1000);
            return output.Result;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or AggregateException)
        {
            return null;
        }
    }
}

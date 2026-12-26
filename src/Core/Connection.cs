#nullable enable
namespace AgentKeys.Core;

using System.Net;

/// <summary>Address and token of OpenBot's local interface. The token never goes to a log or a message.</summary>
public sealed record Connection(string Url, string Token)
{
    public override string ToString() => $"Connection({this.Url})";
}

public interface IConnectionSource
{
    /// <summary>True when OpenBot has written its two connection files.</summary>
    bool Exists();

    /// <summary>The connection, or null when a file is missing or the address is not on this computer.</summary>
    Connection? Read();
}

/// <summary>
/// The two small files that OpenBot writes for scripts on this computer: <c>url</c> and <c>token</c>.
/// These are the only OpenBot files that the plugin reads.
/// </summary>
public sealed class AutomationFolder : IConnectionSource
{
    /// <summary>Another folder, for the tests. The preview tool also uses it.</summary>
    public const string EnvVar = "OPENBOT_AUTOMATION_DIR";

    private readonly string _folder;

    public AutomationFolder(string? folder = null)
    {
        var env = Environment.GetEnvironmentVariable(EnvVar);
        this._folder = folder ?? (string.IsNullOrWhiteSpace(env) ? Paths.InApplicationSupport("OpenBot", "automation") : env);
    }

    public bool Exists() => NonEmpty(Path.Combine(this._folder, "url")) && NonEmpty(Path.Combine(this._folder, "token"));

    public Connection? Read()
    {
        try
        {
            var url = File.ReadAllText(Path.Combine(this._folder, "url")).Trim();
            if (!IsLocal(url))
            {
                return null;
            }

            var token = File.ReadAllText(Path.Combine(this._folder, "token")).Trim();
            return token.Length == 0 || token.Any(char.IsControl) ? null : new Connection(url.TrimEnd('/'), token);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// The token may go only to this computer: http on 127.0.0.1, ::1 or localhost, without a login in the address.
    /// A name such as "127.0.0.1.example.com" is not a local address.
    /// </summary>
    public static bool IsLocal(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttp && uri.UserInfo.Length == 0
        && (uri.Host == "localhost" || (IPAddress.TryParse(uri.Host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address)));

    private static bool NonEmpty(string path)
    {
        try
        {
            return new FileInfo(path) is { Exists: true, Length: > 0 };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

public static class Paths
{
    /// <summary>Another folder for the plugin's own data, for the tests and the preview tool.</summary>
    public const string DataEnvVar = "AGENT_KEYS_DATA";

    public static string InApplicationSupport(params string[] parts) =>
        Path.Combine([Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", .. parts]);

    /// <summary>The plugin's own list of agents (id and name), so that keys keep their names while OpenBot is off.</summary>
    public static string AgentsFile =>
        Path.Combine(Environment.GetEnvironmentVariable(DataEnvVar) is { Length: > 0 } dir ? dir : InApplicationSupport("AgentKeys"), "agents.json");
}

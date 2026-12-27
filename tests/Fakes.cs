namespace AgentKeys.Tests;

using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;

using AgentKeys.Core;

/// <summary>tools/mock-openbot.mjs on a free port, with its own folder.</summary>
public sealed class Mock : IDisposable
{
    private readonly Process _process;
    private readonly HttpClient _http = new();
    private readonly string _url;

    public Mock()
    {
        this.Root = Directory.CreateTempSubdirectory("agent-keys-test-").FullName;
        this.Folder = Path.Combine(this.Root, "automation");
        var node = new[] { Environment.GetEnvironmentVariable("NODE"), "/opt/homebrew/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists) ?? "node";
        this._process = Process.Start(new ProcessStartInfo(node, [Script(), this.Folder]) { RedirectStandardInput = true, RedirectStandardOutput = true })!;
        this._url = this._process.StandardOutput.ReadLine() ?? throw new InvalidOperationException("The mock did not start.");
    }

    public string Root { get; }

    public string Folder { get; }

    public string Token => File.ReadAllText(Path.Combine(this.Folder, "token"));

    public async Task PostAsync(string path, object body) => (await this._http.PostAsJsonAsync(this._url + path, body)).EnsureSuccessStatusCode();

    public Task SetAgentsAsync(params (string Id, string Name)[] agents) => this.PostAsync("/mock/agents", agents.Select(agent => new { id = agent.Id, name = agent.Name }));

    /// <summary>One agent with a status of OpenBot: ready, queued, working or needs-person.</summary>
    public Task SetStatusAsync(string id, string name, string status, string? turnStartedAt = null) => this.PostAsync("/mock/agents", new[] { new { id, name, status, turnStartedAt } });

    public async Task<JsonElement[]> RequestsAsync() => (await this._http.GetFromJsonAsync<JsonElement>(this._url + "/mock/requests")).EnumerateArray().ToArray();

    public void DeleteFiles()
    {
        File.Delete(Path.Combine(this.Folder, "url"));
        File.Delete(Path.Combine(this.Folder, "token"));
    }

    public void Stop()
    {
        this._process.Kill();
        this._process.WaitForExit(2000);
    }

    public void Dispose()
    {
        this.Stop();
        this._process.Dispose();
        this._http.Dispose();
        Directory.Delete(this.Root, true);
    }

    private static string Script([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "..", "tools", "mock-openbot.mjs");
}

public sealed class FakeSystem : ISystem
{
    public bool IsSupportedProcessor { get; set; } = true;

    public List<string?> Opened { get; } = [];

    public bool HasVoice => true;

    public void ShowOpenBot(string? link) => this.Opened.Add(link);

    public void StartVoice(string helper, string socket) => throw new NotSupportedException();
}

/// <summary>An engine on the mock, with a clock that the test moves.</summary>
public sealed class Rig : IDisposable
{
    public Rig()
    {
        this.Engine = this.NewEngine();
    }

    public Mock Mock { get; } = new();

    public FakeSystem System { get; } = new();

    public DateTime Now { get; set; } = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    public List<string> Log { get; } = [];

    public KeypadEngine Engine { get; }

    public string AgentsFile => Path.Combine(this.Mock.Root, "data", "agents.json");

    public KeypadEngine NewEngine() => new(new EngineOptions
    {
        Connection = new AutomationFolder(this.Mock.Folder),
        System = this.System,
        AgentsFile = this.AgentsFile,
        Now = () => this.Now,
        Log = this.Log.Add,
        RequestTimeout = TimeSpan.FromSeconds(3),
    });

    /// <summary>Moves the clock and runs one check.</summary>
    public async Task CheckAsync(double seconds = 2)
    {
        this.Now += TimeSpan.FromSeconds(seconds);
        await this.Engine.CheckAsync();
    }

    public AgentStatus Status(string id) => this.Engine.View(id).Status;

    public void Dispose()
    {
        this.Engine.Dispose();
        this.Mock.Dispose();
    }
}

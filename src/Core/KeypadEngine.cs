#nullable enable
namespace AgentKeys.Core;

using System.Text.Json;

public sealed class EngineOptions
{
    public IConnectionSource Connection { get; set; } = new AutomationFolder();

    public ISystem System { get; set; } = new MacSystem();

    public string AgentsFile { get; set; } = Paths.AgentsFile;

    /// <summary>Lines for the plugin log. They have no agent names and no token.</summary>
    public Action<string>? Log { get; set; }

    public Func<DateTime> Now { get; set; } = () => DateTime.UtcNow;

    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(10);
}

/// <summary>
/// All logic of the plugin, without Logi: which agents exist and what each key shows.
/// It only reads. The plugin draws what <see cref="View"/> returns and passes on the presses.
/// </summary>
public sealed class KeypadEngine : IDisposable
{
    /// <summary>The first version that opens a chat from openbot://chat/local/&lt;id&gt;.</summary>
    public static readonly Version OldestOpenBot = new(0, 96, 2);

    public static readonly TimeSpan Tick = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ListEvery = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan AppEvery = TimeSpan.FromSeconds(10);

    /// <summary>A key that the service has not asked for in this time is not on the keypad.</summary>
    private static readonly TimeSpan WatchFor = TimeSpan.FromSeconds(90);

    /// <summary>OpenBot writes its connection files some seconds after it starts. Until then, do not say "no agents".</summary>
    private static readonly TimeSpan StartTime = TimeSpan.FromSeconds(15);

    /// <summary>With a longer break between two checks, the plugin did not see when the work ended.</summary>
    private static readonly TimeSpan LongestGap = TimeSpan.FromSeconds(15);

    private static readonly TimeSpan ForgetAfter = TimeSpan.FromDays(30);

    private readonly EngineOptions _options;
    private readonly OpenBotClient _client;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private readonly List<Known> _known = [];
    private readonly Dictionary<string, Watched> _watched = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AgentView> _shown = new(StringComparer.Ordinal);
    private HashSet<string>? _listed;
    private AppState _app = new(null, null);
    private DateTime _appChecked = DateTime.MinValue;
    private DateTime _listChecked = DateTime.MinValue;
    private DateTime? _noFilesSince;
    private DateTime _workChecked = DateTime.MinValue;
    private Problem _problem = Problem.Checking;
    private Task? _loop;

    public KeypadEngine(EngineOptions? options = null)
    {
        this._options = options ?? new EngineOptions();
        this._client = new OpenBotClient(this._options.Connection, this._options.RequestTimeout);
        this.LoadAgents();
    }

    /// <summary>The key of this agent must be drawn again.</summary>
    public event Action<string>? AgentChanged;

    /// <summary>The list of agents, a name or the access to an agent changed.</summary>
    public event Action? AgentsChanged;

    public event Action? ProblemChanged;

    public Problem Problem
    {
        get
        {
            lock (this._gate)
            {
                return this._problem;
            }
        }
    }

    public Version? OpenBotVersion
    {
        get
        {
            lock (this._gate)
            {
                return this._app.Version;
            }
        }
    }

    /// <summary>Agents in OpenBot's order, then the agents that the plugin can no longer see.</summary>
    public IReadOnlyList<(Agent Agent, bool HasAccess)> Agents
    {
        get
        {
            lock (this._gate)
            {
                return this._known.Select(known => (known.Agent, this._listed?.Contains(known.Agent.Id) ?? true)).ToArray();
            }
        }
    }

    public void Start() => this._loop ??= Task.Run(this.LoopAsync);

    /// <summary>What the key of this agent shows. The call also means that the key is on the keypad.</summary>
    public AgentView View(string agentId)
    {
        lock (this._gate)
        {
            if (!this._watched.TryGetValue(agentId, out var watched))
            {
                this._watched[agentId] = watched = new Watched();
            }

            watched.Asked = this._options.Now();
            watched.AskedAgain = false;
            return this.ViewLocked(agentId);
        }
    }

    /// <summary>The agents on the keypad that work now. Only their keys move.</summary>
    public IReadOnlyList<string> WorkingAgents()
    {
        lock (this._gate)
        {
            return this.OnKeypadLocked().Where(id => this.ViewLocked(id).Status == AgentStatus.Working).ToArray();
        }
    }

    /// <summary>A press on an agent key: open its chat. Sends nothing to the agent.</summary>
    public void OpenChat(string agentId) => this.Show(ChatLink.For(agentId));

    public void ShowOpenBot() => this.Show(null);

    /// <summary>One check. Public for the tests; the plugin uses <see cref="Start"/>.</summary>
    public async Task CheckAsync(CancellationToken ct = default)
    {
        if (!this._options.System.IsSupportedProcessor)
        {
            this.Publish(Problem.UnsupportedProcessor, false);
            return;
        }

        var files = this._options.Connection.Exists();
        this.CheckApp(files);
        var agentsChanged = files ? await this.CheckListAsync(ct).ConfigureAwait(false) : this.ForgetList();
        this.CheckWork();
        if (files)
        {
            await this.CheckPendingAsync(ct).ConfigureAwait(false);
        }

        this.Publish(this.FindProblem(files), agentsChanged);
        this.AskAgain();
    }

    public void Dispose()
    {
        this._stop.Cancel();
        try
        {
            this._loop?.Wait(TimeSpan.FromSeconds(4));
        }
        catch (AggregateException)
        {
        }

        this._client.Dispose();
    }

    private async Task LoopAsync()
    {
        while (!this._stop.IsCancellationRequested)
        {
            try
            {
                await this.CheckAsync(this._stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (this._stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                this._options.Log?.Invoke($"The check failed: {e.GetType().Name}: {e.Message}");
            }

            await Task.Delay(Tick, this._stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private void Show(string? link)
    {
        try
        {
            this._options.System.ShowOpenBot(link);
        }
        catch (Exception e)
        {
            this._options.Log?.Invoke($"OpenBot did not open: {e.GetType().Name}: {e.Message}");
        }
    }

    private void CheckApp(bool files)
    {
        var now = this._options.Now();
        lock (this._gate)
        {
            // Files that appeared or went away mean that OpenBot started or stopped.
            var flipped = files == this._noFilesSince.HasValue;
            this._noFilesSince = files ? null : this._noFilesSince ?? now;
            if (!flipped && now - this._appChecked < AppEvery)
            {
                return;
            }
        }

        var app = this._options.System.OpenBot();
        lock (this._gate)
        {
            if (app.Running == true && this._app.Running != true && !files)
            {
                this._noFilesSince = now; // OpenBot has just started: give it time to write its files
            }

            this._app = app;
            this._appChecked = now;
        }
    }

    private void CheckWork()
    {
        lock (this._gate)
        {
            if (!this.OnKeypadLocked().Any())
            {
                return;
            }
        }

        if (this._options.System.WorkingFolders() is not { } folders)
        {
            return; // macOS gave no answer: keep what we know
        }

        var parts = folders.SelectMany(folder => folder.Split('/')).ToHashSet(StringComparer.Ordinal);
        var now = this._options.Now();
        lock (this._gate)
        {
            var sawTheEnd = now - this._workChecked <= LongestGap;
            this._workChecked = now;
            foreach (var known in this._known)
            {
                var working = parts.Contains(known.Agent.Id);
                if (working)
                {
                    known.Ended = null;
                }
                else if (known.Working && sawTheEnd)
                {
                    known.Ended = now;
                }

                known.Working = working;
            }
        }
    }

    private bool ForgetList()
    {
        lock (this._gate)
        {
            var had = this._listed is not null;
            this._listed = null;
            this._listChecked = DateTime.MinValue;
            return had;
        }
    }

    private async Task<bool> CheckListAsync(CancellationToken ct)
    {
        var now = this._options.Now();
        lock (this._gate)
        {
            if (now - this._listChecked < (this._listed is null ? RetryEvery : ListEvery))
            {
                return false;
            }

            this._listChecked = now;
        }

        IReadOnlyList<Agent> agents;
        try
        {
            agents = await this._client.ListAgentsAsync(ct).ConfigureAwait(false);
        }
        catch (OpenBotException e)
        {
            this._options.Log?.Invoke($"OpenBot did not give the agent list: {e.Message}");
            var had = this.ForgetList();
            lock (this._gate)
            {
                this._listChecked = now;
            }

            return had;
        }

        bool changed;
        lock (this._gate)
        {
            var before = this._known.Select(known => (known.Agent, this._listed?.Contains(known.Agent.Id) ?? true)).ToArray();
            this._listed = agents.Select(agent => agent.Id).ToHashSet(StringComparer.Ordinal);
            var old = this._known.ToDictionary(known => known.Agent.Id, StringComparer.Ordinal);
            this._known.Clear();
            foreach (var agent in agents)
            {
                var known = old.Remove(agent.Id, out var same) ? same : new Known(agent);
                known.Agent = agent;
                known.Seen = now;
                this._known.Add(known);
            }

            this._known.AddRange(old.Values.Where(known => now - known.Seen < ForgetAfter));
            changed = !before.SequenceEqual(this._known.Select(known => (known.Agent, this._listed.Contains(known.Agent.Id))));
        }

        if (changed)
        {
            this._options.Log?.Invoke($"OpenBot shares {agents.Count} agents with local scripts.");
            this.SaveAgents();
        }

        return changed;
    }

    private async Task CheckPendingAsync(CancellationToken ct)
    {
        string[] ids;
        lock (this._gate)
        {
            ids = this.OnKeypadLocked().Where(id => this._listed?.Contains(id) == true).ToArray();
        }

        foreach (var id in ids)
        {
            try
            {
                var needsPerson = await this._client.NeedsPersonAsync(id, ct).ConfigureAwait(false);
                lock (this._gate)
                {
                    this._watched[id].NeedsPerson = needsPerson;
                }
            }
            catch (OpenBotException)
            {
                // The agent was deleted or OpenBot stopped: get a new list in the next check, and do not ask for the other agents.
                lock (this._gate)
                {
                    this._watched[id].NeedsPerson = false;
                    this._listChecked = DateTime.MinValue;
                }

                return;
            }
        }
    }

    private Problem FindProblem(bool files)
    {
        lock (this._gate)
        {
            if (this._listed is null)
            {
                // Without an answer from macOS, say the simplest cause; its message also names "Local scripts".
                return this._app.Running != true ? Problem.OpenBotOff
                    : files ? Problem.NoConnection
                    : this._options.Now() - this._noFilesSince < StartTime ? Problem.Checking
                    : Problem.NoAgents;
            }

            return this._listed.Count == 0 ? Problem.NoAgents
                : this._app.Version is { } version && version < OldestOpenBot ? Problem.OldOpenBot
                : Problem.None;
        }
    }

    private void Publish(Problem problem, bool agentsChanged)
    {
        var changed = new List<string>();
        bool problemChanged;
        lock (this._gate)
        {
            problemChanged = this._problem != problem;
            this._problem = problem;
            foreach (var id in this.OnKeypadLocked())
            {
                var view = this.ViewLocked(id);
                if (!this._shown.TryGetValue(id, out var before) || before != view)
                {
                    this._shown[id] = view;
                    changed.Add(id);
                }
            }
        }

        if (problemChanged)
        {
            this._options.Log?.Invoke($"State: {problem}.");
            this.ProblemChanged?.Invoke();
        }

        if (agentsChanged)
        {
            this.AgentsChanged?.Invoke();
        }

        foreach (var id in changed)
        {
            this.AgentChanged?.Invoke(id);
        }
    }

    /// <summary>
    /// The service asks for a picture only after a change. So before a key drops out, tell the service that it changed:
    /// when the key is still on the keypad, the service asks for it.
    /// </summary>
    private void AskAgain()
    {
        string[] ids;
        lock (this._gate)
        {
            var now = this._options.Now();
            ids = this.OnKeypadLocked().Where(id => !this._watched[id].AskedAgain && now - this._watched[id].Asked >= WatchFor * 0.6).ToArray();
            foreach (var id in ids)
            {
                this._watched[id].AskedAgain = true;
            }
        }

        foreach (var id in ids)
        {
            this.AgentChanged?.Invoke(id);
        }
    }

    private string[] OnKeypadLocked()
    {
        var now = this._options.Now();
        return this._watched.Where(entry => now - entry.Value.Asked < WatchFor).Select(entry => entry.Key).ToArray();
    }

    private AgentView ViewLocked(string id)
    {
        var known = this._known.Find(agent => agent.Agent.Id == id);
        var name = known?.Agent.Name ?? OpenBotClient.CleanName(null, id);
        AgentView With(AgentStatus status) => new(id, name, status);
        switch (this._problem)
        {
            case Problem.Checking: return With(AgentStatus.Checking);
            case Problem.UnsupportedProcessor: return With(AgentStatus.UnsupportedProcessor);
            case Problem.OpenBotOff: return With(AgentStatus.OpenBotOff);
            case Problem.NoConnection: return With(AgentStatus.NoConnection);
        }

        if (known is null || this._listed?.Contains(id) != true)
        {
            return With(AgentStatus.NoAccess);
        }

        return this._watched.TryGetValue(id, out var watched) && watched.NeedsPerson ? With(AgentStatus.NeedsPerson)
            : known.Working ? With(AgentStatus.Working)
            : this._problem == Problem.OldOpenBot ? With(AgentStatus.OldOpenBot)
            : new AgentView(id, name, AgentStatus.Idle, known.Ended is { } ended ? Texts.Age(this._options.Now() - ended) : null);
    }

    private void LoadAgents()
    {
        try
        {
            if (!File.Exists(this._options.AgentsFile))
            {
                return;
            }

            foreach (var item in JsonSerializer.Deserialize<List<Saved>>(File.ReadAllText(this._options.AgentsFile)) ?? [])
            {
                if (item?.Id is { } id && ChatLink.IsValidId(id) && this._options.Now() - item.Seen < ForgetAfter && this._known.All(known => known.Agent.Id != id))
                {
                    this._known.Add(new Known(new Agent(id, OpenBotClient.CleanName(item.Name, id))) { Seen = item.Seen });
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            this._options.Log?.Invoke($"The saved agent list cannot be read: {e.GetType().Name}");
        }
    }

    private void SaveAgents()
    {
        try
        {
            Saved[] items;
            lock (this._gate)
            {
                items = this._known.Select(known => new Saved(known.Agent.Id, known.Agent.Name, known.Seen)).ToArray();
            }

            Directory.CreateDirectory(Path.GetDirectoryName(this._options.AgentsFile)!);
            File.WriteAllText(this._options.AgentsFile, JsonSerializer.Serialize(items));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            this._options.Log?.Invoke($"The agent list cannot be saved: {e.GetType().Name}");
        }
    }

    private sealed record Saved(string? Id, string? Name, DateTime Seen);

    private sealed class Known(Agent agent)
    {
        public Agent Agent { get; set; } = agent;

        public DateTime Seen { get; set; }

        public bool Working { get; set; }

        /// <summary>When the plugin itself saw the end of the work.</summary>
        public DateTime? Ended { get; set; }
    }

    private sealed class Watched
    {
        public DateTime Asked { get; set; }

        public bool AskedAgain { get; set; }

        public bool NeedsPerson { get; set; }
    }
}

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
    /// <summary>The first version that says in GET /v1/agents what each agent does.</summary>
    public const string OldestOpenBot = "0.96.6";

    public static readonly TimeSpan Tick = TimeSpan.FromSeconds(2);

    /// <summary>With no agent key on the keypad, only the list of actions needs the agents.</summary>
    private static readonly TimeSpan ListEvery = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(5);

    /// <summary>A key that the service has not asked for in this time is not on the keypad.</summary>
    private static readonly TimeSpan WatchFor = TimeSpan.FromSeconds(90);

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
    private DateTime _listChecked = DateTime.MinValue;
    private DateTime _listReceived = DateTime.MinValue;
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
        var agentsChanged = files ? await this.CheckListAsync(ct).ConfigureAwait(false) : this.ForgetList();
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
            var every = this._listed is null ? RetryEvery : this.OnKeypadLocked().Length > 0 ? TimeSpan.Zero : ListEvery;
            if (now - this._listChecked < every)
            {
                return false;
            }

            this._listChecked = now;
        }

        IReadOnlyList<ListedAgent> agents;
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
            this._listed = agents.Select(listed => listed.Agent.Id).ToHashSet(StringComparer.Ordinal);
            var old = this._known.ToDictionary(known => known.Agent.Id, StringComparer.Ordinal);
            this._known.Clear();
            var sawTheEnd = now - this._listReceived <= LongestGap;
            this._listReceived = now;
            foreach (var (agent, activity, inTurn) in agents)
            {
                var known = old.Remove(agent.Id, out var same) ? same : new Known(agent);
                known.Agent = agent;
                known.Seen = now;
                known.Activity = activity;
                known.Ended = inTurn ? null : known.InTurn && sawTheEnd ? now : known.Ended;
                known.InTurn = inTurn;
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

    private Problem FindProblem(bool files)
    {
        lock (this._gate)
        {
            return !files ? Problem.Offline
                : this._listed is null ? Problem.NoAnswer
                : this._listed.Count == 0 ? Problem.NoAgents
                : this._known.Any(known => known.Activity == AgentActivity.Missing && this._listed.Contains(known.Agent.Id)) ? Problem.OldOpenBot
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
            case Problem.Offline: return With(AgentStatus.Offline);
            case Problem.NoAnswer: return With(AgentStatus.NoAnswer);
        }

        if (known is null || this._listed?.Contains(id) != true)
        {
            return With(AgentStatus.NoAccess);
        }

        return known.Activity switch
        {
            AgentActivity.Missing => With(AgentStatus.OldOpenBot),
            AgentActivity.NeedsPerson => With(AgentStatus.NeedsPerson),
            AgentActivity.Working => With(AgentStatus.Working),
            AgentActivity.Queued => With(AgentStatus.Queued),
            AgentActivity.Ready => new AgentView(id, name, AgentStatus.Ready, known.Ended is { } ended ? Texts.Age(this._options.Now() - ended) : null),
            _ => With(AgentStatus.Unknown),
        };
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

        public AgentActivity Activity { get; set; }

        public bool InTurn { get; set; }

        /// <summary>When the plugin itself saw the end of the work.</summary>
        public DateTime? Ended { get; set; }
    }

    private sealed class Watched
    {
        public DateTime Asked { get; set; }

        public bool AskedAgain { get; set; }
    }
}

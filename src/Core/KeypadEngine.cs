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

    /// <summary>So long one check may ask what the agents wait for. The states and the answers of the user do not wait longer.</summary>
    public TimeSpan WhatForTimeout { get; set; } = TimeSpan.FromSeconds(1.5);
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

    /// <summary>An agent that OpenBot does not list for this time loses its place and its avatar.</summary>
    private static readonly TimeSpan ForgetAfter = TimeSpan.FromDays(30);

    /// <summary>The file also says when each agent was last seen, so save it from time to time without a change.</summary>
    private static readonly TimeSpan SaveEvery = TimeSpan.FromDays(1);

    /// <summary>New avatars for so many agents in one check, so the states never wait long. The agents on the keypad come first.</summary>
    private const int AvatarsInCheck = 4;

    /// <summary>So many agents one check asks what they wait for. The others have their turn in the next check.</summary>
    private const int RequestsInCheck = 6;

    /// <summary>An agent stops waiting after some minutes, but its question stays open. So the key "Who waits" asks the others too, this seldom.</summary>
    private static readonly TimeSpan OpenQuestionsEvery = TimeSpan.FromSeconds(20);

    /// <summary>After OpenBot gave no avatar, ask for it again only then.</summary>
    private static readonly TimeSpan AvatarRetry = TimeSpan.FromMinutes(5);

    private readonly EngineOptions _options;
    private readonly string _avatars;
    private readonly OpenBotClient _client;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private readonly object _saveGate = new();
    private readonly List<Known> _known = [];
    private readonly Dictionary<string, Watched> _watched = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AgentView> _shown = new(StringComparer.Ordinal);
    private readonly Watched _waitingKey = new();
    private WaitingView? _waitingShown;
    private HashSet<string>? _listed;
    private DateTime _listChecked = DateTime.MinValue;
    private DateTime _listReceived = DateTime.MinValue;
    private DateTime _saved = DateTime.MinValue;
    private Problem _problem = Problem.Checking;
    private Task? _loop;

    public KeypadEngine(EngineOptions? options = null)
    {
        this._options = options ?? new EngineOptions();
        this._client = new OpenBotClient(this._options.Connection, this._options.RequestTimeout);
        this._avatars = Path.Combine(Path.GetDirectoryName(this._options.AgentsFile)!, "avatars");
        this.LoadAgents();
    }

    /// <summary>The key of this agent must be drawn again.</summary>
    public event Action<string>? AgentChanged;

    /// <summary>The list of agents, a name or the access to an agent changed.</summary>
    public event Action? AgentsChanged;

    public event Action? ProblemChanged;

    /// <summary>The key "Who waits" must be drawn again.</summary>
    public event Action? WaitingChanged;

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

    /// <summary>The avatar of an agent (null: initials), and whether the user chose it.</summary>
    public (Character? Character, bool Chosen) CharacterOf(string agentId)
    {
        lock (this._gate)
        {
            return this.FindLocked(agentId) is { } known ? (known.Character, known.Chosen) : (null, false);
        }
    }

    /// <summary>The avatar that the agent has in OpenBot, also when the user chose a character. Null: OpenBot did not give it yet.</summary>
    public Portrait? PortraitOf(string agentId)
    {
        lock (this._gate)
        {
            return this.FindLocked(agentId)?.Portrait;
        }
    }

    /// <summary>
    /// How many agents can have a key that opens their page. Logi knows such a key by the name of a class, so the number is
    /// fixed. The other agents are in the "Agents" folder.
    /// </summary>
    public const int Slots = 16;

    /// <summary>The agent of this slot, or null. An agent keeps its slot until the plugin forgets the agent.</summary>
    public string? AgentInSlot(int slot)
    {
        lock (this._gate)
        {
            return this._known.Find(known => known.Slot == slot)?.Agent.Id;
        }
    }

    /// <summary>The avatar that "automatic" gives this agent.</summary>
    public Character? AutomaticFor(string agentId)
    {
        lock (this._gate)
        {
            return this.FindLocked(agentId) is { Chosen: false } known ? known.Character : this.FirstFreeLocked(agentId);
        }
    }

    public string NameOf(string agentId)
    {
        lock (this._gate)
        {
            return this.FindLocked(agentId)?.Agent.Name ?? OpenBotClient.CleanName(null, agentId);
        }
    }

    /// <summary>The name of another agent whose key shows this character.</summary>
    public string? OtherAgentWith(Character character, string agentId)
    {
        lock (this._gate)
        {
            return this._known.Find(known => known.Character == character && (known.Chosen || known.Portrait is null) && known.Agent.Id != agentId)?.Agent.Name;
        }
    }

    /// <summary>
    /// The user chooses an avatar, or null for "automatic". The other agents keep theirs, also when two are then the same:
    /// the user sees in the folder who has it.
    /// </summary>
    public void Choose(string agentId, Character? character)
    {
        lock (this._gate)
        {
            if (this.FindLocked(agentId) is not { } known || (character is not null && !Character.Queue.Contains(character)))
            {
                return;
            }

            if (character is not null)
            {
                known.Character = character;
            }
            else if (known.Chosen)
            {
                known.Character = this.FirstFreeLocked(agentId);
            }

            known.Chosen = character is not null;
        }

        this.SaveAgents();
        this.AgentChanged?.Invoke(agentId);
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

            // The key is back. What it showed long ago says nothing about its picture now, so the next check draws it again.
            if (!this.IsOnKeypadLocked(watched))
            {
                this._shown.Remove(agentId);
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

    /// <summary>The agents that wait for the user. onKeypad: the service asks for a picture of the key "Who waits" or of its list.</summary>
    public WaitingView Waiting(bool onKeypad)
    {
        lock (this._gate)
        {
            if (onKeypad)
            {
                if (!this.IsOnKeypadLocked(this._waitingKey))
                {
                    this._waitingShown = null; // as in View
                    this._known.ForEach(known => known.ForgetOpen()); // nobody asked for a while, so the key starts with "checking"
                }

                this._waitingKey.Asked = this._options.Now();
                this._waitingKey.AskedAgain = false;
            }

            return this.WaitingLocked();
        }
    }

    /// <summary>Does not mean that the key is on the keypad: a page that nobody sees must not keep the plugin asking.</summary>
    public bool Works(string agentId)
    {
        lock (this._gate)
        {
            return this.ViewLocked(agentId).Status == AgentStatus.Working;
        }
    }

    /// <summary>The user lets programs only see this agent: no answers and no voice.</summary>
    public bool IsViewOnly(string agentId)
    {
        lock (this._gate)
        {
            return this.FindLocked(agentId)?.ViewOnly == true;
        }
    }

    /// <summary>OpenBot lists this agent now and takes answers for it. Else a request on the page is old.</summary>
    public bool TakesAnswers(string agentId)
    {
        lock (this._gate)
        {
            return this._listed?.Contains(agentId) == true && this.FindLocked(agentId) is { ViewOnly: false };
        }
    }

    /// <summary>A press on an agent key: open its chat. Sends nothing to the agent.</summary>
    public void OpenChat(string agentId) => this.Show(ChatLink.For(agentId));

    public void ShowOpenBot() => this.Show(null);

    /// <summary>For the page of one agent: how long it works, the messages that wait, and its routines.</summary>
    public (TimeSpan? Works, int Queued, int Routines) FactsOf(string agentId)
    {
        lock (this._gate)
        {
            return this.FindLocked(agentId) is { } known && this._listed?.Contains(agentId) == true
                ? (known.Started is { } started && known.InTurn ? TimeSpan.FromTicks(Math.Max(0, (this._options.Now() - started).Ticks)) : null, known.Queued, known.Routines) : (null, 0, 0);
        }
    }

    /// <summary>The microphone, when the package has its helper at this path.</summary>
    public Voice NewVoice(string helper) =>
        new(socket => this._options.System.StartVoice(helper, socket), Path.GetDirectoryName(this._options.AgentsFile)!, this.SendMessageAsync, this._options.Log, this._options.Now, this._options.System.HasVoice);

    /// <summary>The log says only what happened, not the words.</summary>
    public async Task<SendOutcome> SendMessageAsync(string agentId, string text)
    {
        var outcome = SendOutcome.Unclear;
        try
        {
            outcome = await this._client.SendMessageAsync(agentId, text, this._stop.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is OpenBotException or OperationCanceledException)
        {
        }

        this._options.Log?.Invoke($"Spoken message: {outcome}.");
        return outcome;
    }

    public Task<IReadOnlyList<PendingRequest>> PendingAsync(string agentId) => this._client.PendingAsync(agentId, this._stop.Token);

    /// <summary>Sends the answer that the user pressed. The log says only what happened, not to what.</summary>
    public async Task<SendOutcome> AnswerAsync(PendingRequest request, bool accept, string? choice)
    {
        var outcome = SendOutcome.Unclear;
        try
        {
            outcome = await this._client.AnswerAsync(request, accept, choice, this._stop.Token).ConfigureAwait(false);
        }
        catch (OpenBotException)
        {
        }

        this._options.Log?.Invoke($"Answer to a request ({request.Kind}): {outcome}.");
        return outcome;
    }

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
        if (files)
        {
            if (await this.AskWhatForAsync(ct).ConfigureAwait(false))
            {
                this.Publish(this.FindProblem(files), false);
            }

            await this.GetAvatarsAsync(ct).ConfigureAwait(false);
        }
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
                this._options.Log?.Invoke($"The check failed: {e.GetType().Name}");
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
            this._options.Log?.Invoke($"OpenBot did not open: {e.GetType().Name}");
        }
    }

    private bool ForgetList()
    {
        lock (this._gate)
        {
            var had = this._listed is not null;
            this._listed = null;
            this._known.ForEach(known =>
            {
                known.Asks = null;
                known.ForgetOpen();
            });
            this._listChecked = DateTime.MinValue;
            return had;
        }
    }

    private async Task<bool> CheckListAsync(CancellationToken ct)
    {
        var now = this._options.Now();
        lock (this._gate)
        {
            var every = this._listed is null ? RetryEvery : this.OnKeypadLocked().Length > 0 || this.IsOnKeypadLocked(this._waitingKey) ? TimeSpan.Zero : ListEvery;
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
        bool save;
        lock (this._gate)
        {
            var before = this._known.Select(known => (known.Agent, this._listed?.Contains(known.Agent.Id) ?? true, known.ViewOnly)).ToArray();
            this._listed = agents.Select(listed => listed.Agent.Id).ToHashSet(StringComparer.Ordinal);
            var old = this._known.ToDictionary(known => known.Agent.Id, StringComparer.Ordinal);
            this._known.Clear();
            var sawTheEnd = now - this._listReceived <= LongestGap;
            this._listReceived = now;
            foreach (var (agent, activity, inTurn, started, queued, routines, viewOnly, avatar) in agents)
            {
                var known = old.Remove(agent.Id, out var same) ? same : new Known(agent);
                known.Agent = agent;
                known.Seen = now;
                known.Activity = activity;
                known.Ended = inTurn ? null : known.InTurn && sawTheEnd ? now : known.Ended;
                known.InTurn = inTurn;
                if (viewOnly || (known.WaitsSince is not null && activity != AgentActivity.NeedsPerson))
                {
                    known.ForgetOpen(); // it stopped waiting: answered, or the question is only open now
                }

                known.WaitsSince = activity != AgentActivity.NeedsPerson ? null : known.WaitsSince ?? now;
                known.Asks = activity != AgentActivity.NeedsPerson || viewOnly ? null : known.Asks;
                (known.Started, known.Queued, known.Routines, known.ViewOnly, known.AvatarVersion) = (started, queued, routines, viewOnly, avatar);
                this._known.Add(known);
            }

            // Gone from the list: what these agents waited for is over for the plugin.
            foreach (var known in old.Values)
            {
                (known.Asks, known.WaitsSince) = (null, null);
                known.ForgetOpen();
            }

            this._known.AddRange(old.Values.Where(known => now - known.Seen < ForgetAfter));
            foreach (var known in old.Values.Where(known => now - known.Seen >= ForgetAfter && known.Portrait is not null))
            {
                this.DeletePortrait(known.Agent.Id);
            }

            changed = !before.SequenceEqual(this._known.Select(known => (known.Agent, this._listed.Contains(known.Agent.Id), known.ViewOnly)));
            save = this.GiveCharactersLocked() || changed || now - this._saved >= SaveEvery;
        }

        if (changed)
        {
            this._options.Log?.Invoke($"OpenBot shares {agents.Count} agents with local scripts.");
        }

        if (save)
        {
            this.SaveAgents();
        }

        return changed;
    }

    /// <summary>Gets the avatars that are new or changed in OpenBot, and draws the keys again. A missing avatar is not a problem: the key shows a character.</summary>
    private async Task GetAvatarsAsync(CancellationToken ct)
    {
        var now = this._options.Now();
        (string Id, string Version)[] wanted;
        lock (this._gate)
        {
            var onKeypad = this.OnKeypadLocked();
            wanted = this._known
                .Where(known => this._listed?.Contains(known.Agent.Id) == true && known.AvatarVersion is not null && known.AvatarVersion != known.Portrait?.Version && now >= known.AskAvatar)
                .OrderBy(known => onKeypad.Contains(known.Agent.Id) ? 0 : 1).Take(AvatarsInCheck).Select(known => (known.Agent.Id, known.AvatarVersion!)).ToArray();
        }

        var got = new List<string>();
        var failed = false;
        foreach (var (id, version) in wanted)
        {
            // OpenBot is slow or gone: the states of the agents come first, the avatars later.
            if (failed)
            {
                break;
            }

            Portrait? portrait = null;
            try
            {
                portrait = await this._client.AvatarAsync(id, version, ct).ConfigureAwait(false);
                portrait?.Save(this._avatars, id);
            }
            catch (Exception e) when (e is OpenBotException or IOException or UnauthorizedAccessException)
            {
                this._options.Log?.Invoke($"An avatar did not come or was not saved: {e.GetType().Name}");
                failed = true;
            }

            lock (this._gate)
            {
                if (this.FindLocked(id) is { } known)
                {
                    known.Portrait = portrait ?? known.Portrait;
                    known.AskAvatar = portrait is null ? now + AvatarRetry : DateTime.MinValue;
                }
            }

            if (portrait is not null)
            {
                got.Add(id);
            }
        }

        if (got.Count == 0)
        {
            return;
        }

        this._options.Log?.Invoke($"New avatars from OpenBot: {got.Count}.");
        this.SaveAgents();
        foreach (var id in got)
        {
            this.AgentChanged?.Invoke(id);
        }
    }

    /// <summary>
    /// Asks what the agents on the keypad wait for: an approval, an answer or a step in the browser. True when that changed.
    /// It comes after the states, so they never wait for it. An agent with view only does not tell it.
    /// </summary>
    private async Task<bool> AskWhatForAsync(CancellationToken ct)
    {
        string[] wanted;
        lock (this._gate)
        {
            var onKeypad = this.OnKeypadLocked();
            var all = this.IsOnKeypadLocked(this._waitingKey);
            var now = this._options.Now();

            // One line for all, the longest ago first: so each one has its turn, also when OpenBot is slow or one agent always fails.
            wanted = this._known
                .Where(known => !known.ViewOnly && this._listed?.Contains(known.Agent.Id) == true)
                .Where(known => known.Activity == AgentActivity.NeedsPerson ? all || onKeypad.Contains(known.Agent.Id)
                    : all && (known.OpenQuestion != false || now - known.AskedWhatFor >= OpenQuestionsEvery))
                .OrderBy(known => known.AskedWhatFor).Take(RequestsInCheck).Select(known => known.Agent.Id).ToArray();
        }

        var changed = false;
        var failed = false;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(this._options.WhatForTimeout);
        foreach (var id in wanted)
        {
            // OpenBot is slow or gone: the others do not wait for it too.
            if (failed)
            {
                break;
            }

            RequestKind? asks = null;
            IReadOnlyList<PendingRequest>? requests = null;
            try
            {
                requests = await this._client.PendingAsync(id, limit.Token).ConfigureAwait(false);
                asks = requests.FirstOrDefault(request => !request.IsDetached)?.Kind;
            }
            catch (Exception e) when (e is OpenBotException || (e is OperationCanceledException && !ct.IsCancellationRequested))
            {
                // The others used up the time: this one keeps its word and is the first in the next check.
                if (limit.IsCancellationRequested && id != wanted[0])
                {
                    break;
                }

                // Without an answer, the word from before could be wrong: the key shows "your turn".
                failed = true;
            }

            lock (this._gate)
            {
                if (this.FindLocked(id) is { } known)
                {
                    // A request can be newer than the list, which still says that the agent is ready. Then it counts too.
                    var waits = known.Activity == AgentActivity.NeedsPerson;
                    var open = requests?.FirstOrDefault(request => request.IsDetached || !waits);
                    var before = (known.Asks, known.OpenQuestion, known.OpenKind, known.OpenFailed);
                    known.Asks = waits ? asks : null;
                    (known.OpenQuestion, known.OpenKind, known.OpenFailed) = (requests is null ? null : open is not null, open?.Kind, requests is null);
                    known.OpenSince = open is null ? null : known.OpenSince ?? this._options.Now();
                    known.AskedWhatFor = this._options.Now();
                    changed |= before != (known.Asks, known.OpenQuestion, known.OpenKind, known.OpenFailed);
                }
            }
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
        var waitingChanged = false;
        lock (this._gate)
        {
            problemChanged = this._problem != problem;
            this._problem = problem;
            if (this.IsOnKeypadLocked(this._waitingKey) && this.WaitingLocked() is { } waiting && !waiting.SameAs(this._waitingShown))
            {
                this._waitingShown = waiting;
                waitingChanged = true;
            }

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

        if (waitingChanged)
        {
            this.WaitingChanged?.Invoke();
        }
    }

    /// <summary>
    /// The service asks for a picture only after a change. So before a key drops out, tell the service that it changed:
    /// when the key is still on the keypad, the service asks for it.
    /// </summary>
    private void AskAgain()
    {
        string[] ids;
        bool waiting;
        lock (this._gate)
        {
            var now = this._options.Now();
            waiting = this.IsOnKeypadLocked(this._waitingKey) && !this._waitingKey.AskedAgain && now - this._waitingKey.Asked >= WatchFor * 0.6;
            this._waitingKey.AskedAgain |= waiting;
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

        if (waiting)
        {
            this.WaitingChanged?.Invoke();
        }
    }

    private string[] OnKeypadLocked()
    {
        var now = this._options.Now();
        return this._watched.Where(entry => now - entry.Value.Asked < WatchFor).Select(entry => entry.Key).ToArray();
    }

    private bool IsOnKeypadLocked(Watched watched) => this._options.Now() - watched.Asked < WatchFor;

    private WaitingView WaitingLocked()
    {
        var listed = this._problem == Problem.None ? this._known.Where(known => this._listed?.Contains(known.Agent.Id) == true).ToArray() : [];

        // First the agents that stand still, then those that went on and left a question open.
        AgentView[] agents =
        [
            .. listed.Where(known => known.Activity == AgentActivity.NeedsPerson).OrderBy(known => known.WaitsSince).Select(known => this.ViewLocked(known.Agent.Id)),
            .. listed.Where(known => known.Activity != AgentActivity.NeedsPerson && known.OpenQuestion == true).OrderBy(known => known.OpenSince)
                .Select(known => this.ViewLocked(known.Agent.Id) with { Status = AgentStatus.NeedsPerson, Asks = known.OpenKind, Age = null, Works = null }),
        ];

        // "Nobody waits" only when each agent answered the last time. View only does not tell of open questions.
        var unknown = listed.Where(known => !known.ViewOnly && known.OpenQuestion is null).ToArray();
        var failed = unknown.Any(known => known.OpenFailed);
        return new WaitingView(
            this._problem == Problem.None && agents.Length == 0 && unknown.Length > 0 && !failed ? Problem.Checking : this._problem,
            agents,
            listed.Length,
            !failed && listed.Length > 0 && listed.All(known => known.Activity is not (AgentActivity.Unknown or AgentActivity.Missing)));
    }

    private Known? FindLocked(string id) => this._known.Find(known => known.Agent.Id == id);

    /// <summary>The first character of the queue that no other agent has. Null when all are taken.</summary>
    private Character? FirstFreeLocked(string exceptId)
    {
        var taken = this._known.Where(known => known.Agent.Id != exceptId).Select(known => known.Character).ToHashSet();
        return Character.Queue.FirstOrDefault(character => !taken.Contains(character));
    }

    /// <summary>Gives a character to each agent that has none. An agent never loses the one it has.</summary>
    private bool GiveCharactersLocked()
    {
        var gave = false;
        foreach (var known in this._known.Where(known => known.Character is null))
        {
            known.Character = this.FirstFreeLocked(known.Agent.Id);
            gave |= known.Character is not null;
        }

        foreach (var known in this._known.Where(known => known.Slot is null))
        {
            var taken = this._known.Select(other => other.Slot).ToHashSet();
            known.Slot = Enumerable.Range(0, Slots).Cast<int?>().FirstOrDefault(slot => !taken.Contains(slot));
            gave |= known.Slot is not null;
        }

        return gave;
    }

    private AgentView ViewLocked(string id)
    {
        var known = this.FindLocked(id);
        var name = known?.Agent.Name ?? OpenBotClient.CleanName(null, id);
        var portrait = known is { Chosen: false } ? known.Portrait : null;
        AgentView With(AgentStatus status) => new(id, name, status, null, known?.Character, portrait);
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
            AgentActivity.NeedsPerson => With(AgentStatus.NeedsPerson) with { Asks = known.Asks, Queued = known.Queued },
            AgentActivity.Working => With(AgentStatus.Working) with { Works = known.Started is { } started ? Texts.Lasts(TimeSpan.FromTicks(Math.Max(0, (this._options.Now() - started).Ticks))) : null, Queued = known.Queued },
            AgentActivity.Queued => With(AgentStatus.Queued) with { Queued = known.Queued },
            AgentActivity.Ready => new AgentView(id, name, AgentStatus.Ready, known.Ended is { } ended ? Texts.Age(this._options.Now() - ended) : null, known.Character, portrait),
            _ => With(AgentStatus.Unknown),
        };
    }

    private const long MaxFileSize = 1024 * 1024;

    private void LoadAgents()
    {
        try
        {
            var file = new FileInfo(this._options.AgentsFile);
            if (!file.Exists)
            {
                return;
            }

            if (file.Length > MaxFileSize)
            {
                this._options.Log?.Invoke("The saved agent list is too large and is not used.");
                return;
            }

            foreach (var item in JsonSerializer.Deserialize<List<Saved>>(File.ReadAllText(this._options.AgentsFile)) ?? [])
            {
                if (item?.Id is { } id && ChatLink.IsValidId(id) && this.FindLocked(id) is null)
                {
                    // Files from 0.2 have no avatar: the agent gets one below, in the order of the file.
                    var character = Character.Parse(item.Avatar);
                    this._known.Add(new Known(new Agent(id, OpenBotClient.CleanName(item.Name, id))) { Seen = item.Seen, Character = character, Chosen = item.Chosen && character is not null, Portrait = item.Picture is { } version ? this.LoadPortrait(id, version) : null, Slot = item.Slot is >= 0 and < Slots && this._known.All(known => known.Slot != item.Slot) ? item.Slot : null });
                }
            }

            if (this.GiveCharactersLocked())
            {
                this.SaveAgents();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            this._options.Log?.Invoke($"The saved agent list cannot be read: {e.GetType().Name}");
        }
    }

    private Portrait? LoadPortrait(string agentId, string version)
    {
        try
        {
            return Portrait.Load(this._avatars, agentId, version);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void DeletePortrait(string agentId)
    {
        try
        {
            Portrait.Delete(this._avatars, agentId);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            this._options.Log?.Invoke($"An old avatar cannot be deleted: {e.GetType().Name}");
        }
    }

    private void SaveAgents()
    {
        lock (this._saveGate)
        {
            try
            {
                Saved[] items;
                lock (this._gate)
                {
                    items = this._known.Select(known => new Saved(known.Agent.Id, known.Agent.Name, known.Seen, known.Character?.ToString(), known.Chosen, known.Slot, known.Portrait?.Version)).ToArray();
                    this._saved = this._options.Now();
                }

                // First a new file, then the exchange: a crash cannot leave half a file and lose the choices of the user.
                // Only this user can read it. CreateNew does not follow a link that someone put in the place of the new file.
                Directory.CreateDirectory(Path.GetDirectoryName(this._options.AgentsFile)!);
                var draft = this._options.AgentsFile + ".new";
                File.Delete(draft);
                using (var stream = new FileStream(draft, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite }))
                {
                    JsonSerializer.Serialize(stream, items);
                }

                File.Move(draft, this._options.AgentsFile, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                this._options.Log?.Invoke($"The agent list cannot be saved: {e.GetType().Name}");
            }
        }
    }

    private sealed record Saved(string? Id, string? Name, DateTime Seen, string? Avatar = null, bool Chosen = false, int? Slot = null, string? Picture = null);

    private sealed class Known(Agent agent)
    {
        public Agent Agent { get; set; } = agent;

        public DateTime Seen { get; set; }

        public AgentActivity Activity { get; set; }

        public bool InTurn { get; set; }

        public DateTime? Started { get; set; }

        public int Queued { get; set; }

        public int Routines { get; set; }

        public bool ViewOnly { get; set; }

        /// <summary>The avatar. Null: all characters are taken, so the key shows initials.</summary>
        public Character? Character { get; set; }

        /// <summary>The avatar from OpenBot. Null: OpenBot is older than 0.97, or the picture did not come yet.</summary>
        public Portrait? Portrait { get; set; }

        /// <summary>The avatar that OpenBot has now.</summary>
        public string? AvatarVersion { get; set; }

        public DateTime AskAvatar { get; set; }

        /// <summary>The user chose the avatar in the "Avatars" folder.</summary>
        public bool Chosen { get; set; }

        /// <summary>The place of the key that opens the page of this agent. Null when all places are taken.</summary>
        public int? Slot { get; set; }

        /// <summary>What the agent waits for. Null: it does not wait, it has view only, or OpenBot did not say it yet.</summary>
        public RequestKind? Asks { get; set; }

        public DateTime AskedWhatFor { get; set; }

        /// <summary>A question is open that does not stop the agent. Null: OpenBot did not say it yet, or its last answer failed.</summary>
        public bool? OpenQuestion { get; set; }

        public RequestKind? OpenKind { get; set; }

        public bool OpenFailed { get; set; }

        public DateTime? OpenSince { get; set; }

        public void ForgetOpen() => (this.OpenQuestion, this.OpenKind, this.OpenFailed, this.OpenSince) = (null, null, false, null);

        /// <summary>Since when the plugin sees that the agent waits for the user.</summary>
        public DateTime? WaitsSince { get; set; }

        /// <summary>When the plugin itself saw the end of the work.</summary>
        public DateTime? Ended { get; set; }
    }

    private sealed class Watched
    {
        public DateTime Asked { get; set; } = DateTime.MinValue;

        public bool AskedAgain { get; set; }
    }
}

#nullable enable
namespace AgentKeys.Core;

public enum PageTileKind
{
    Agent,
    Back,
    OpenChat,
    Text,

    /// <summary>A number or a time, with its name on the band.</summary>
    Value,
    Choice,
    Approve,
    Decline,
    Empty,

    /// <summary>There are no agents.</summary>
    NoAgents,
}

/// <summary>Small: a name of a part of the request, in grey.</summary>
public sealed record TextLine(string Text, bool Small = false);

/// <summary>One key of the "Agents" folder. Active is false for an answer that cannot be sent now.</summary>
public sealed record PageTile(PageTileKind Kind, string AgentId = "", string Label = "", IReadOnlyList<TextLine>? Lines = null, bool Active = true);

/// <summary>
/// The steps of the "Agents" folder: the list of agents, then one page for one agent with what it does and what it asks.
/// Only here the plugin sends something to OpenBot, and only after a press on an answer. The rules:
/// all words of a request must be on the page, or there is no answer key;
/// a new request takes no press in its first second, so a press meant for the old page does nothing;
/// one press sends one answer, and it is never sent again.
/// </summary>
public sealed class AgentPage(KeypadEngine engine, Func<DateTime>? clock = null)
{
    public const string Exit = AvatarPicker.Exit;

    /// <summary>Of the 9 keys, 3 are for the words of the request.</summary>
    public const int TextKeys = 3;

    /// <summary>A text key has this many lines, and this many font sizes of width.</summary>
    public const int LinesOnKey = 7;
    public const double LineWidth = 8.0;

    /// <summary>A choice has a band, so there is less room.</summary>
    private const int LinesOnChoice = 5;

    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ShowResult = TimeSpan.FromSeconds(3);

    private const char Separator = '|'; // cannot be in an agent id
    private const string NoAgents = "none";

    private readonly Func<DateTime> _now = clock ?? (() => DateTime.UtcNow);
    private readonly object _gate = new();
    private string? _agentId;
    private bool _asked;
    private bool _failed;
    private PendingRequest? _request;
    private int _waiting;
    private int _number;
    private DateTime _since;
    private SendOutcome? _outcome;
    private DateTime _resultUntil;
    private bool _hadResult;

    /// <summary>The keys or their pictures changed.</summary>
    public event Action? Changed;

    /// <summary>Back to the list of agents.</summary>
    public void Reset() => this.Open(null);

    /// <summary>The agents of the list, or the one of the page: the folder moves the dots of those that work.</summary>
    public IReadOnlyList<string> AgentsOnKeys()
    {
        lock (this._gate)
        {
            return this._agentId is { } id ? [id] : engine.Agents.Select(entry => entry.Agent.Id).ToArray();
        }
    }

    public IReadOnlyList<string> Keys()
    {
        lock (this._gate)
        {
            var agents = engine.Agents.Select(entry => entry.Agent.Id).ToArray();
            if (this._agentId is not { } id || !agents.Contains(id))
            {
                return Pages(Exit, agents.Length == 0 ? [NoAgents] : agents.Select(agent => Key("agent", agent)));
            }

            var keys = new List<string> { Key("state", id), Key("chat", id) };
            if (this._request is not { } request)
            {
                keys.AddRange(this._failed || this.HasResultLocked() ? [Key("note", id)] : [Key("time", id), Key("queue", id), Key("routines", id)]);
            }
            else
            {
                var number = this._number.ToString();
                keys.AddRange(Enumerable.Range(0, TextKeys).Select(i => Key("text", id, number, i.ToString())));
                if (this.CanAnswerLocked())
                {
                    keys.AddRange(request.Kind == RequestKind.Approval ? [Key("yes", id, number), Key("no", id, number)]
                        : request.Choices.Select((_, i) => Key("choice", id, number, i.ToString())));
                }
            }

            // Always whole pages, so no key of the page before stays.
            while (keys.Count % (AvatarPicker.KeysOnPage - 1) != 0)
            {
                keys.Add(Key("empty", keys.Count.ToString()));
            }

            return Pages(Key("back", id), keys);
        }
    }

    /// <summary>A press. The task ends when OpenBot has the answer; other keys are done at once.</summary>
    public Task PressAsync(string key)
    {
        switch (key.Split(Separator))
        {
            case ["agent", var id]:
                this.Open(id);
                return this.RefreshAsync();
            case ["back", ..]:
                this.Open(null);
                break;
            case ["state" or "chat", var id]:
                engine.OpenChat(id);
                break;
            case [NoAgents]:
                engine.ShowOpenBot();
                break;
            case ["yes", var id, var number]:
                return this.AnswerAsync(id, number, true, null);
            case ["no", var id, var number]:
                return this.AnswerAsync(id, number, false, null);
            case ["choice", var id, var number, var place] when int.TryParse(place, out var index):
                return this.AnswerAsync(id, number, true, index);
        }

        return Task.CompletedTask;
    }

    /// <summary>Asks OpenBot what the agent of the open page waits for.</summary>
    public async Task RefreshAsync()
    {
        string? id;
        lock (this._gate)
        {
            id = this._agentId;
        }

        if (id is null)
        {
            return;
        }

        IReadOnlyList<PendingRequest>? requests = null;
        try
        {
            requests = await engine.PendingAsync(id).ConfigureAwait(false);
        }
        catch (OpenBotException)
        {
            // Without an answer the page shows no request: an old one must not be approved.
        }

        bool changed;
        lock (this._gate)
        {
            if (this._agentId != id)
            {
                return;
            }

            var next = requests?.FirstOrDefault();
            var before = (this._asked, this._failed, this._waiting, this._number);
            this._asked = true;
            this._failed = requests is null;
            this._waiting = requests?.Count ?? 0;
            if (next is null ? this._request is not null : !next.SameAs(this._request))
            {
                this._request = next;
                this._number++;
                this._since = this._now();
                this._outcome = null;
            }

            var result = this.HasResultLocked();
            changed = before != (this._asked, this._failed, this._waiting, this._number) || result != this._hadResult;
            this._hadResult = result;
        }

        if (changed)
        {
            this.Changed?.Invoke();
        }
    }

    /// <summary>What a key shows. Null for a key that is not from this folder.</summary>
    public PageTile? Tile(string key, Texts texts)
    {
        var parts = key.Split(Separator);
        var id = parts.Length > 1 ? parts[1] : string.Empty;
        lock (this._gate)
        {
            var current = parts.Length > 2 && parts[2] == this._number.ToString() ? this._request : null;
            var facts = engine.FactsOf(id);
            switch (parts)
            {
                case ["agent" or "state", _]:
                    return new PageTile(PageTileKind.Agent, id);
                case ["back", ..]:
                    return new PageTile(PageTileKind.Back, id, texts.Back);
                case ["chat", _]:
                    return new PageTile(PageTileKind.OpenChat, id, texts.OpenChat);
                case ["time", _]:
                    return new PageTile(PageTileKind.Value, id, facts.Works is null ? engine.View(id).Age is null ? texts.State : texts.Ended : texts.Works, One(facts.Works is { } works ? Texts.Age(works) : engine.View(id).Age ?? texts.OnKey(engine.View(id).Status)));
                case ["queue", _]:
                    return new PageTile(PageTileKind.Value, id, texts.InQueue, One(facts.Queued.ToString()));
                case ["routines", _]:
                    return new PageTile(PageTileKind.Value, id, texts.Routines, One(facts.Routines.ToString()));
                case ["note", _]:
                    return new PageTile(PageTileKind.Text, id, string.Empty, Wrap(this.HasResultLocked() ? texts.OnKey(SendOutcome.Sent) : texts.OnKey(AgentStatus.NoAnswer)));
                case ["text", _, _, var place] when current is not null && int.TryParse(place, out var index):
                    return new PageTile(PageTileKind.Text, id, string.Empty, this.WordsLocked(current, texts).Chunk(LinesOnKey).ElementAtOrDefault(index) ?? []);
                case ["yes", ..] when current is not null:
                    return new PageTile(PageTileKind.Approve, id, this._outcome is { } sent ? texts.OnKey(sent) : texts.Approve, null, this._outcome is null);
                case ["no", ..] when current is not null:
                    return new PageTile(PageTileKind.Decline, id, texts.Decline, null, this._outcome is null);
                case ["choice", _, _, var place] when current is not null && int.TryParse(place, out var index) && index < current.Choices.Count:
                    return new PageTile(PageTileKind.Choice, id, this._outcome is { } state ? texts.OnKey(state) : $"{texts.Answer} {index + 1}", ChoiceLines(current.Choices[index]), this._outcome is null);
                case ["text" or "yes" or "no" or "choice" or "empty", ..]:
                    return new PageTile(PageTileKind.Empty);
                case [NoAgents]:
                    return new PageTile(PageTileKind.NoAgents);
                default:
                    return null;
            }
        }
    }

    private void Open(string? id)
    {
        lock (this._gate)
        {
            (this._agentId, this._request, this._outcome, this._asked, this._failed, this._waiting) = (id, null, null, false, false, 0);
            this._number++;
            this._resultUntil = DateTime.MinValue;
        }

        this.Changed?.Invoke();
    }

    private async Task AnswerAsync(string id, string number, bool accept, int? choice)
    {
        PendingRequest request;
        lock (this._gate)
        {
            if (this._agentId != id || number != this._number.ToString() || this._request is null || !this.CanAnswerLocked() || this._outcome is not null
                || this._now() - this._since < Settle || (choice is { } place && place >= this._request.Choices.Count))
            {
                return;
            }

            request = this._request;
            this._outcome = SendOutcome.Sending;
        }

        this.Changed?.Invoke();
        var outcome = await engine.AnswerAsync(request, accept, choice is { } index ? request.Choices[index].Label : null).ConfigureAwait(false);
        lock (this._gate)
        {
            if (this._agentId == id && number == this._number.ToString())
            {
                this._outcome = outcome;
            }

            // Also when the page already saw that the request is gone.
            if (this._agentId == id && outcome == SendOutcome.Sent)
            {
                this._resultUntil = this._now() + ShowResult;
            }
        }

        this.Changed?.Invoke();
        await this.RefreshAsync().ConfigureAwait(false);
    }

    private bool HasResultLocked() => this._now() < this._resultUntil;

    /// <summary>All words of the request are on the page, and each choice fits on its key.</summary>
    private bool CanAnswerLocked() =>
        this._request is { CanAnswer: true } request
        && new[] { Texts.English, Texts.Polish }.All(texts => Words(request, this._waiting, texts).Count <= TextKeys * LinesOnKey)
        && request.Choices.All(choice => Wrap(choice.Shown).Count <= LinesOnChoice);

    private IReadOnlyList<TextLine> WordsLocked(PendingRequest request, Texts texts)
    {
        var words = Words(request, this._waiting, texts);
        if (this.CanAnswerLocked())
        {
            return words;
        }

        // The start of the request, and at the end where to answer it.
        var note = Wrap(request.Kind == RequestKind.Browser ? texts.NeedsBrowser : texts.AnswerInOpenBot);
        var room = (TextKeys - 1) * LinesOnKey;
        var start = words.Count > room ? [.. words.Take(room - 1), new TextLine("…")] : words.ToList();
        while (start.Count % LinesOnKey != 0)
        {
            start.Add(new TextLine(string.Empty));
        }

        return [.. start, .. note];
    }

    /// <summary>The words of the request, key after key. Each part gets its own key when there is room for that.</summary>
    private static List<TextLine> Words(PendingRequest request, int waiting, Texts texts)
    {
        var parts = request.Details.Select(detail => (List<TextLine>)[new TextLine(texts.Name(detail.Kind), true), .. Wrap(detail.Kind == DetailKind.Network ? texts.Yes : detail.Text)]).ToList();
        if (waiting > 1 && parts.Count > 0)
        {
            parts[0].Insert(0, new TextLine($"1 / {waiting}", true));
        }

        var separate = parts.Sum(part => (part.Count + LinesOnKey - 1) / LinesOnKey) <= TextKeys;
        var lines = new List<TextLine>();
        foreach (var part in parts)
        {
            // A name alone on the last line of a key would be far from its text.
            while (lines.Count % LinesOnKey != 0 && (separate || lines.Count % LinesOnKey == LinesOnKey - 1))
            {
                lines.Add(new TextLine(string.Empty));
            }

            lines.AddRange(part);
        }

        return lines;
    }

    private static List<TextLine> ChoiceLines(Choice choice)
    {
        var lines = Wrap(choice.Shown);
        var more = Wrap(choice.Description).Select(line => line with { Small = true }).ToList();
        var room = LinesOnChoice - lines.Count;
        return [.. lines, .. more.Count <= room ? more : room > 0 ? [.. more.Take(room - 1), new TextLine("…", true)] : []];
    }

    private static List<TextLine> Wrap(string text) => KeyText.Wrap(text, LineWidth).Select(line => new TextLine(line)).ToList();

    private static TextLine[] One(string text) => [new TextLine(text)];

    private static string Key(params string[] parts) => string.Join(Separator, parts);

    private static string[] Pages(string first, IEnumerable<string> keys) =>
        keys.Chunk(AvatarPicker.KeysOnPage - 1).SelectMany(page => page.Prepend(first)).ToArray();
}

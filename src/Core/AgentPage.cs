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

    /// <summary>The microphone. Active while it listens.</summary>
    Talk,

    /// <summary>The microphone while the words wait: a short press sends them at once, a hold records again.</summary>
    SendNow,
    Empty,

    /// <summary>There are no agents.</summary>
    NoAgents,

    /// <summary>In the list of the key "Who waits": nobody waits, or the plugin cannot know it.</summary>
    Nobody,
}

/// <summary>Small: a name of a part of the request, in grey.</summary>
public sealed record TextLine(string Text, bool Small = false);

/// <summary>The letters on a text key: as large as the request allows. All numbers are parts of the key.</summary>
public sealed record TextSize(double Font, double Step, double LineWidth, int LinesOnKey, int LinesOnChoice)
{
    public static readonly TextSize Large = new(0.147, 0.172, 6.2, 5, 4);
    public static readonly TextSize Medium = new(0.121, 0.138, 7.5, 7, 5);
    public static readonly IReadOnlyList<TextSize> All = [Large, Medium];
}

/// <summary>One key of the page. Active is false for an answer that cannot be sent now.</summary>
public sealed record PageTile(PageTileKind Kind, string AgentId = "", string Label = "", IReadOnlyList<TextLine>? Lines = null, bool Active = true, TextSize? Size = null);

/// <summary>
/// The page of one agent with what it does and what it asks. In the "Agents" folder the list of agents comes first. With
/// "only", the page is for that agent and there is no list. With "waiting", the list has only the agents that wait for the
/// user, and with one of them its page opens at once. When nobody waits, the list says so and has all agents.
/// From here the plugin sends something to OpenBot: an answer, only after a press on it, and the words that the user spoke
/// while the microphone key was down, see <see cref="Voice"/>. The rules for an answer:
/// all words of a request must be on the page, or there is no answer key. When only the choices are too long for their keys,
/// a press on a choice shows all its words, and a second key sends it, one second after the keypad got all of them;
/// a new request takes no press in its first second, so a press meant for the old page does nothing;
/// one press sends one answer, and it is never sent again.
/// </summary>
public sealed class AgentPage(KeypadEngine engine, Func<DateTime>? clock = null, Func<string?>? only = null, Voice? voice = null, bool waiting = false)
{
    /// <summary>
    /// The Logi service has the first of the 9 keys. Then the agent and "Open chat", and two rows of 3 for the request.
    /// </summary>
    private const int Row = 3;
    private const int Cells = 2 * Row;

    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ShowResult = TimeSpan.FromSeconds(3);

    private const char Separator = '|'; // cannot be in an agent id
    private const string NoAgents = "none";
    private const string Nobody = "nobody";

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
    private int? _picked;

    /// <summary>Another number each time the user opens or leaves a choice, so a key from before does nothing.</summary>
    private int _view;
    private readonly HashSet<string> _unseen = new(StringComparer.Ordinal);
    private DateTime _seenAt;

    /// <summary>The keys or their pictures changed.</summary>
    public event Action? Changed;

    /// <summary>The start: the list of agents, or the page of the only one that waits.</summary>
    public void Reset() => this.Open(waiting && engine.Waiting(onKeypad: false).Agents is [var one] ? one.Id : null);

    /// <summary>The agents of the list, or the one of the page: the folder moves the dots of those that work.</summary>
    public IReadOnlyList<string> AgentsOnKeys()
    {
        lock (this._gate)
        {
            return this.AgentLocked() is { } id ? [id] : only is not null ? [] : this.ListLocked().Agents;
        }
    }

    public IReadOnlyList<string> Keys()
    {
        lock (this._gate)
        {
            var agents = engine.Agents.Select(entry => entry.Agent.Id).ToArray();
            if (this.AgentLocked() is not { } id || !agents.Contains(id))
            {
                if (only is not null || agents.Length == 0)
                {
                    return [NoAgents];
                }

                var list = this.ListLocked();
                return [.. list.Nobody ? [Nobody] : Array.Empty<string>(), .. list.Agents.Select(agent => Key("agent", agent))];
            }

            var first = Key(only is null ? "back" : "state", id);
            var number = this._number.ToString();
            var cells = new List<string>();
            if (this.VoiceOf(id) is { State: VoiceState.Text or VoiceState.Sending or VoiceState.Sent or VoiceState.Problem } said)
            {
                cells.AddRange([Key("said", id, "0"), Key("said", id, "1"), Key("said", id, "2")]);
                cells.AddRange(said.State == VoiceState.Text ? [Key("clear", id), Key("sends", id)] : []);
            }
            else if (this.RequestLocked(id) is not { } request)
            {
                cells.AddRange(this._failed || this.HasResultLocked() ? [Key("note", id)] : [Key("time", id), Key("queue", id), Key(engine.IsViewOnly(id) ? "view" : "routines", id)]);
            }
            else
            {
                var layout = this.LayoutLocked(request);
                if (layout.TwoSteps && this._picked is { } picked)
                {
                    var view = this._view.ToString();
                    cells.AddRange(FullKeys(id, number, view, request.Choices[picked]));
                    while (cells.Count < Row)
                    {
                        cells.Add(Key("empty", cells.Count.ToString()));
                    }

                    cells.AddRange([Key("send", id, number, view), Key("unpick", id, number, view)]);
                    return this.PagesLocked(id, first, cells);
                }

                cells.AddRange(Enumerable.Range(0, layout.TextKeys).Select(i => Key("text", id, number, i.ToString())));
                string[] answers = !layout.CanAnswer ? [] : request.Kind == RequestKind.Approval ? [Key("yes", id, number), Key("no", id, number)]
                    : request.Choices.Select((_, i) => layout.TwoSteps ? Key("pick", id, number, this._view.ToString(), i.ToString()) : Key("choice", id, number, i.ToString())).ToArray();

                // The answers have their own row, except when all fits on one page only without that.
                while (cells.Count < Row && answers.Length > 0 && (answers.Length <= Row || cells.Count + answers.Length > Cells))
                {
                    cells.Add(Key("empty", cells.Count.ToString()));
                }

                cells.AddRange(answers);
            }

            return this.PagesLocked(id, first, cells);
        }
    }

    /// <summary>The keypad got the picture of this key. A choice with long words can go only when all of them were there.</summary>
    public void Shown(string key, PageTile tile)
    {
        lock (this._gate)
        {
            // A picture without the words, for example while the access is away, does not count.
            if (tile.Kind == PageTileKind.Text && this._unseen.Remove(key) && this._unseen.Count == 0)
            {
                this._seenAt = this._now();
            }
        }
    }

    /// <summary>The keys with words of the choice that the keypad did not get yet. The folder offers them again.</summary>
    public IReadOnlyList<string> Unseen()
    {
        lock (this._gate)
        {
            return [.. this._unseen];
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
            case [NoAgents] or [Nobody]:
                engine.ShowOpenBot();
                break;
            case ["clear", _]:
                voice?.Clear();
                break;
            case ["yes", var id, var number]:
                return this.AnswerAsync(id, number, true, null);
            case ["no", var id, var number]:
                return this.AnswerAsync(id, number, false, null);
            case ["choice", var id, var number, var place] when int.TryParse(place, out var index):
                return this.AnswerAsync(id, number, true, index);
            case ["send", var id, var number, var view]:
                return this.AnswerAsync(id, number, true, null, view);
            case ["pick", var id, var number, var view, var place] when int.TryParse(place, out var index):
                this.Pick(id, number, view, index);
                break;
            case ["unpick", var id, var number, var view]:
                this.Pick(id, number, view, null);
                break;
        }

        return Task.CompletedTask;
    }

    /// <summary>The microphone key goes down or up. watched: the keypad repeats while the key is down.</summary>
    public void Talk(string key, bool down, Texts texts, bool watched = false, string place = "")
    {
        if (key.Split(Separator) is ["talk", var id])
        {
            if (down)
            {
                if (!engine.IsViewOnly(id))
                {
                    voice?.Press(id, texts.Locale, watched, place, tapSends: true);
                }
            }
            else
            {
                voice?.Release();
            }
        }
    }

    /// <summary>Asks OpenBot what the agent of the open page waits for.</summary>
    public async Task RefreshAsync()
    {
        string? id;
        lock (this._gate)
        {
            id = this.AgentLocked();
        }

        if (id is null)
        {
            return;
        }

        IReadOnlyList<PendingRequest>? requests = null;
        try
        {
            requests = engine.IsViewOnly(id) ? [] : await engine.PendingAsync(id).ConfigureAwait(false);
        }
        catch (OpenBotException)
        {
            // Without an answer the page shows no request: an old one must not be approved.
        }

        bool changed;
        lock (this._gate)
        {
            if (this.AgentLocked() != id)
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
                this._picked = null;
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
            var current = parts.Length > 2 && parts[2] == this._number.ToString() ? this.RequestLocked(id) : null;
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
                case ["talk", _]:
                    var now = this.VoiceOf(id);
                    return new PageTile(now is { State: VoiceState.Text, CanSend: true } ? PageTileKind.SendNow : PageTileKind.Talk, id, texts.OnKey(now), null, now?.State == VoiceState.Listening);
                case ["clear", _]:
                    return new PageTile(PageTileKind.Decline, id, texts.Clear);
                case ["sends", _]:
                    return new PageTile(PageTileKind.Value, id, texts.SendsIn, One($"{this.VoiceOf(id)?.Seconds} s"));
                case ["said", _, var part] when int.TryParse(part, out var at):
                    return this.SaidLocked(id, at, texts);
                case ["queue", _]:
                    return new PageTile(PageTileKind.Value, id, texts.InQueue, One(facts.Queued.ToString()));
                case ["routines", _]:
                    return new PageTile(PageTileKind.Value, id, texts.Routines, One(facts.Routines.ToString()));
                case ["view", _]:
                    return new PageTile(PageTileKind.Text, id, string.Empty, Wrap(texts.ViewOnly, TextSize.Large), true, TextSize.Large);
                case ["note", _]:
                    return new PageTile(PageTileKind.Text, id, string.Empty, Wrap(this.HasResultLocked() ? texts.OnKey(SendOutcome.Sent) : texts.OnKey(AgentStatus.NoAnswer), TextSize.Large), true, TextSize.Large);
                case ["text", _, _, var place] when current is not null && int.TryParse(place, out var index):
                    var layout = this.LayoutLocked(current);
                    return new PageTile(PageTileKind.Text, id, string.Empty, this.WordsLocked(current, layout, texts).Chunk(layout.Size.LinesOnKey).ElementAtOrDefault(index) ?? [], true, layout.Size);
                case ["yes", ..] when current is not null:
                    return new PageTile(PageTileKind.Approve, id, this._outcome is { } sent ? texts.OnKey(sent) : texts.Approve, null, this._outcome is null);
                case ["no", ..] when current is not null:
                    return new PageTile(PageTileKind.Decline, id, texts.Decline, null, this._outcome is null);
                case ["choice", _, _, var place] when current is not null && int.TryParse(place, out var index) && index < current.Choices.Count:
                    return new PageTile(PageTileKind.Choice, id, this._outcome is { } state ? texts.OnKey(state) : $"{texts.Answer} {index + 1}", ChoiceLines(current.Choices[index], SizeOf(current)!), this._outcome is null, SizeOf(current));
                case ["pick", _, _, var view, var place] when current is not null && view == this._view.ToString() && int.TryParse(place, out var index) && index < current.Choices.Count && LabelSize(current) is { } letters:
                    return new PageTile(PageTileKind.Choice, id, this._outcome is { } after ? texts.OnKey(after) : $"{texts.Answer} {index + 1} …", ShortLines(current.Choices[index], letters), this._outcome is null, letters);
                case ["full", _, _, var view, var part] when current is not null && view == this._view.ToString() && this._picked is { } picked && int.TryParse(part, out var at):
                    var full = FullSize(current.Choices[picked]);
                    return new PageTile(PageTileKind.Text, id, string.Empty, ChoiceLines(current.Choices[picked], full).Chunk(full.LinesOnKey).ElementAtOrDefault(at) ?? [], true, full);
                case ["send", _, _, var view] when current is not null && view == this._view.ToString() && this._picked is not null:
                    return new PageTile(PageTileKind.Approve, id, this._outcome is { } result ? texts.OnKey(result) : texts.Send, null, this._outcome is null);
                case ["unpick", _, _, var view] when current is not null && view == this._view.ToString() && this._picked is not null:
                    return new PageTile(PageTileKind.Decline, id, texts.Back);
                case ["text" or "yes" or "no" or "choice" or "pick" or "full" or "send" or "unpick" or "empty", ..]:
                    return new PageTile(PageTileKind.Empty);
                case [NoAgents]:
                    return new PageTile(PageTileKind.NoAgents);
                case [Nobody]:
                    return new PageTile(PageTileKind.Nobody, string.Empty, texts.WhoWaits);
                default:
                    return null;
            }
        }
    }

    /// <summary>The cells under the agent and "Open chat", on as many pages as they need.</summary>
    private List<string> PagesLocked(string id, string first, List<string> cells)
    {
        var keys = new List<string> { first, Key("chat", id) };
        for (var i = 0; i < cells.Count; i++)
        {
            if (keys.Count % AvatarPicker.KeysOnPage == 0)
            {
                keys.Add(first);
            }

            keys.Add(cells[i]);
        }

        // Always whole pages, so no key of the page before stays.
        while (keys.Count % AvatarPicker.KeysOnPage != 0)
        {
            keys.Add(Key("empty", "end" + keys.Count));
        }

        // The corner under "Open chat", when no answer needs it.
        if (voice is not null && !engine.IsViewOnly(id) && keys[AvatarPicker.KeysOnPage - 1].StartsWith("empty", StringComparison.Ordinal))
        {
            keys[AvatarPicker.KeysOnPage - 1] = Key("talk", id);
        }

        return keys;
    }

    private void Open(string? id)
    {
        // The words and "Clear" leave the keys here, so words that wait may not go any more.
        voice?.Clear();
        lock (this._gate)
        {
            (this._agentId, this._request, this._outcome, this._asked, this._failed, this._waiting) = (id, null, null, false, false, 0);
            this._picked = null;
            this._number++;
            this._resultUntil = DateTime.MinValue;
        }

        this.Changed?.Invoke();
    }

    /// <summary>Shows all words of one choice, or the question again. Sends nothing.</summary>
    private void Pick(string id, string number, string view, int? choice)
    {
        lock (this._gate)
        {
            if (this.AgentLocked() != id || number != this._number.ToString() || this.RequestLocked(id) is not { } shown || !this.LayoutLocked(shown).TwoSteps || choice >= shown.Choices.Count
                || view != this._view.ToString() || (choice is null) == (this._picked is null)
                || (choice is not null && (this._outcome is not null || this._now() - this._since < Settle)))
            {
                return;
            }

            this._picked = choice;
            this._view++;
            this._unseen.Clear();
            if (choice is { } picked)
            {
                this._unseen.UnionWith(FullKeys(id, number, this._view.ToString(), shown.Choices[picked]));
            }
        }

        this.Changed?.Invoke();
    }

    private async Task AnswerAsync(string id, string number, bool accept, int? choice, string? view = null)
    {
        PendingRequest request;
        lock (this._gate)
        {
            if (this.AgentLocked() != id || number != this._number.ToString() || this.RequestLocked(id) is not { } shown || !this.LayoutLocked(shown).CanAnswer || this._outcome is not null
                || this._now() - this._since < Settle || (choice is { } place && place >= shown.Choices.Count)

                // A choice with long words goes only from the page that shows all of them, and not with the same quick press.
                || (choice is not null && this.LayoutLocked(shown).TwoSteps)
                || (view is not null && (view != this._view.ToString() || this._picked is null || this._unseen.Count > 0 || this._now() - this._seenAt < Settle)))
            {
                return;
            }

            request = shown;
            choice = view is null ? choice : this._picked;
            this._outcome = SendOutcome.Sending;
        }

        this.Changed?.Invoke();
        var outcome = await engine.AnswerAsync(request, accept, choice is { } index ? request.Choices[index].Label : null).ConfigureAwait(false);
        lock (this._gate)
        {
            if (this.AgentLocked() == id && number == this._number.ToString())
            {
                this._outcome = outcome;
            }

            // Also when the page already saw that the request is gone.
            if (this.AgentLocked() == id && outcome == SendOutcome.Sent)
            {
                this._resultUntil = this._now() + ShowResult;
            }
        }

        this.Changed?.Invoke();
        await this.RefreshAsync().ConfigureAwait(false);
    }

    private bool HasResultLocked() => this._now() < this._resultUntil;

    private VoiceView? VoiceOf(string id) => voice?.View is { } view && view.AgentId == id ? view : null;

    private PageTile SaidLocked(string id, int part, Texts texts)
    {
        var view = this.VoiceOf(id);
        var text = view is null ? string.Empty : view.State == VoiceState.Problem ? texts.VoiceProblem(view.Problem) : view.State == VoiceState.Sent ? texts.OnKey(SendOutcome.Sent) : view.Text;
        var size = TextSize.All.FirstOrDefault(size => Wrap(text, size).Count <= Row * size.LinesOnKey) ?? TextSize.Medium;
        var lines = Wrap(text, size);
        if (lines.Count > Row * size.LinesOnKey)
        {
            lines = [.. lines.Take((Row * size.LinesOnKey) - 1), new TextLine("…")];
        }

        return new PageTile(PageTileKind.Text, id, string.Empty, lines.Chunk(size.LinesOnKey).ElementAtOrDefault(part) ?? [], true, size);
    }

    private (bool Nobody, string[] Agents) ListLocked()
    {
        var who = waiting ? engine.Waiting(onKeypad: false).Agents.Select(agent => agent.Id).ToArray() : [];
        return who.Length > 0 ? (false, who) : (waiting, engine.Agents.Select(entry => entry.Agent.Id).ToArray());
    }

    private string? AgentLocked() => only is null ? this._agentId : only();

    /// <summary>The request, only when it is from this agent and the agent still takes answers.</summary>
    private PendingRequest? RequestLocked(string id) => this._request?.AgentId == id && engine.TakesAnswers(id) ? this._request : null;

    /// <summary>How the request goes on the keys. Without room for all of its words there is no answer key.</summary>
    private sealed record Layout(bool CanAnswer, TextSize Size, int TextKeys, bool TwoSteps = false);

    private Layout LayoutLocked(PendingRequest request)
    {
        // Two answers leave room for one more key with text.
        var most = request.Kind == RequestKind.Approval || request.Choices.Count <= Row - 1 ? Row + 1 : Row;
        var twoSteps = SizeOf(request) is null;
        if (request.CanAnswer && (!twoSteps || (LabelSize(request) is not null && request.Choices.All(choice => KeysFor(choice) <= Row + 1))))
        {
            foreach (var size in TextSize.All)
            {
                var keys = new[] { Texts.English, Texts.Polish }.Max(texts => (Words(request, this._waiting, size, most, texts).Count + size.LinesOnKey - 1) / size.LinesOnKey);
                if (keys <= most)
                {
                    return new Layout(true, size, keys, twoSteps);
                }
            }
        }

        return new Layout(false, TextSize.Medium, Row);
    }

    /// <summary>The largest letters with which each choice fits on its key with its whole description. Null when none do.</summary>
    private static TextSize? SizeOf(PendingRequest request) =>
        TextSize.All.FirstOrDefault(size => request.Choices.All(choice => ChoiceLines(choice, size).Count <= size.LinesOnChoice));

    /// <summary>The same only for the choices without their descriptions.</summary>
    private static TextSize? LabelSize(PendingRequest request) =>
        TextSize.All.FirstOrDefault(size => request.Choices.All(choice => Wrap(choice.Shown, size).Count <= size.LinesOnChoice));

    /// <summary>The choice and the start of its description. "…" says that there is more.</summary>
    private static List<TextLine> ShortLines(Choice choice, TextSize size)
    {
        var lines = ChoiceLines(choice, size);
        return lines.Count <= size.LinesOnChoice ? lines
            : Wrap(choice.Shown, size).Count == size.LinesOnChoice ? lines[..size.LinesOnChoice] : [.. lines[..(size.LinesOnChoice - 1)], new TextLine("…", true)];
    }

    /// <summary>The page of one choice: the largest letters with which it needs few keys.</summary>
    private static TextSize FullSize(Choice choice) =>
        TextSize.All.FirstOrDefault(size => ChoiceLines(choice, size).Count <= Row * size.LinesOnKey) ?? TextSize.Medium;

    private static IEnumerable<string> FullKeys(string id, string number, string view, Choice choice) =>
        Enumerable.Range(0, KeysFor(choice)).Select(i => Key("full", id, number, view, i.ToString()));

    private static int KeysFor(Choice choice) =>
        (ChoiceLines(choice, FullSize(choice)).Count + FullSize(choice).LinesOnKey - 1) / FullSize(choice).LinesOnKey;

    private IReadOnlyList<TextLine> WordsLocked(PendingRequest request, Layout layout, Texts texts)
    {
        var (size, keys) = (layout.Size, layout.TextKeys);
        if (layout.CanAnswer)
        {
            return Words(request, this._waiting, size, request.Kind == RequestKind.Approval || request.Choices.Count <= Row - 1 ? Row + 1 : Row, texts);
        }

        // The start of the request, and at the end where to answer it.
        var words = Words(request, this._waiting, size, keys - 1, texts);
        var note = Wrap(request.Kind == RequestKind.Browser ? texts.NeedsBrowser : texts.AnswerInOpenBot, size);
        var room = (keys - 1) * size.LinesOnKey;
        var start = words.Count > room ? [.. words.Take(room - 1), new TextLine("…")] : words;
        Fill(start, size);
        return [.. start, .. note];
    }

    /// <summary>The words of the request, key after key. Each part gets its own key when there is room for that.</summary>
    private static List<TextLine> Words(PendingRequest request, int waiting, TextSize size, int keys, Texts texts)
    {
        var parts = request.Details.Select(detail => (List<TextLine>)
        [
            .. Wrap(detail.Title.Length > 0 ? detail.Title : texts.Name(detail.Kind), size).Select(line => line with { Small = true }),
            .. Wrap(detail.Kind == DetailKind.Network ? texts.Yes : detail.Text, size),
        ]).ToList();
        if (waiting > 1 && parts.Count > 0)
        {
            parts[0].Insert(0, new TextLine($"1 / {waiting}", true));
        }

        var separate = parts.Sum(part => (part.Count + size.LinesOnKey - 1) / size.LinesOnKey) <= keys;
        var lines = new List<TextLine>();
        foreach (var part in parts)
        {
            // A name alone on the last line of a key would be far from its text.
            if (separate || lines.Count % size.LinesOnKey == size.LinesOnKey - 1)
            {
                Fill(lines, size);
            }

            lines.AddRange(part);
        }

        return lines;
    }

    private static void Fill(List<TextLine> lines, TextSize size)
    {
        while (lines.Count % size.LinesOnKey != 0)
        {
            lines.Add(new TextLine(string.Empty));
        }
    }

    /// <summary>All words of a choice.</summary>
    private static List<TextLine> ChoiceLines(Choice choice, TextSize size) =>
        [.. Wrap(choice.Shown, size), .. Wrap(choice.Description, size).Select(line => line with { Small = true })];

    private static List<TextLine> Wrap(string text, TextSize size) => KeyText.Wrap(text, size.LineWidth).Select(line => new TextLine(line)).ToList();

    private static TextLine[] One(string text) => [new TextLine(text)];

    private static string Key(params string[] parts) => string.Join(Separator, parts);
}

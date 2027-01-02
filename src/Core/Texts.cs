#nullable enable
namespace AgentKeys.Core;

/// <summary>What stops the whole plugin, or None.</summary>
public enum Problem
{
    None,

    /// <summary>The first check has not ended yet.</summary>
    Checking,
    UnsupportedProcessor,

    /// <summary>No connection files. OpenBot is off, or "Local scripts" is off for all agents: OpenBot deletes the files in both cases.</summary>
    Offline,

    /// <summary>OpenBot gave an empty list.</summary>
    NoAgents,

    /// <summary>The connection files are there, but OpenBot does not answer.</summary>
    NoAnswer,

    /// <summary>OpenBot does not say what its agents do.</summary>
    OldOpenBot,
}

public enum AgentStatus
{
    Checking,
    UnsupportedProcessor,
    Offline,
    NoAnswer,

    /// <summary>"Local scripts" is off for this agent, or the agent was deleted.</summary>
    NoAccess,
    OldOpenBot,

    /// <summary>OpenBot has a status that this version of the plugin does not know.</summary>
    Unknown,
    Ready,
    Queued,
    Working,
    NeedsPerson,
}

/// <summary>
/// One agent key. Age is the time since the plugin saw the agent end its work, or null. Portrait is the avatar from OpenBot and
/// comes first. No character means initials. Asks: what the agent waits for, or null when the plugin does not know it.
/// Works: for how long the agent works. Queued: the messages that wait.
/// </summary>
public sealed record AgentView(string Id, string Name, AgentStatus Status, string? Age = null, Character? Character = null, Portrait? Portrait = null, RequestKind? Asks = null, string? Works = null, int Queued = 0);

/// <summary>
/// The key "Who waits": the agents that wait for the user, the longest first, and how many agents the plugin sees.
/// Sure is false when OpenBot has a status that the plugin does not know: then "nobody waits" could be wrong.
/// </summary>
public sealed record WaitingView(Problem Problem, IReadOnlyList<AgentView> Agents, int Seen, bool Sure)
{
    public bool SameAs(WaitingView? other) =>
        other is not null && (this.Problem, this.Seen, this.Sure) == (other.Problem, other.Seen, other.Sure) && this.Agents.SequenceEqual(other.Agents);
}

/// <summary>All words on the keys and in Options+, in English and Polish. Words on a key must be short.</summary>
public sealed class Texts
{
    public static readonly Texts English = new(false);
    public static readonly Texts Polish = new(true);

    private readonly bool _polish;

    private Texts(bool polish) => this._polish = polish;

    /// <summary>Polish for "pl" and "pl-PL", English for all other languages.</summary>
    public static Texts For(string? language) =>
        language is not null && (language.Equals("pl", StringComparison.OrdinalIgnoreCase) || language.StartsWith("pl-", StringComparison.OrdinalIgnoreCase)) ? Polish : English;

    public string ShowOpenBot => this.Pick("Show OpenBot", "Pokaż OpenBot");

    /// <summary>The key that opens the folder where the user chooses avatars.</summary>
    public string Avatars => this.Pick("Avatars", "Awatary");

    public string Automatic => this.Pick("Automatic", "Automatycznie");

    /// <summary>On the page of an agent that programs may only see.</summary>
    public string ViewOnly => this.Pick("View only. Answer in OpenBot", "Tylko podgląd. Pisz w OpenBocie");

    /// <summary>The same choice, when the key then shows the avatar that the agent has in OpenBot.</summary>
    public string FromOpenBot => this.Pick("As in OpenBot", "Z OpenBota");

    public string Back => this.Pick("Back", "Wstecz");

    /// <summary>The language that the microphone helper listens for.</summary>
    public string Locale => this.Pick("en-US", "pl-PL");

    public string Clear => this.Pick("Clear", "Skasuj");

    /// <summary>On the key of an agent: the seconds until the words go, and what a press does.</summary>
    public string ClearIn(int seconds) => this.Pick($"Clear? {seconds}", $"Skasuj? {seconds}");

    public string SendsIn => this.Pick("Sends in", "Wyślę za");

    public string OnKey(VoiceView? voice) => voice?.State switch
    {
        VoiceState.Starting or VoiceState.Working or VoiceState.Sending => this.Pick("Wait", "Czekaj"),
        VoiceState.Asking => this.Pick("See Mac", "Zobacz Maca"),
        VoiceState.Downloading => this.Pick($"Loading {voice.Percent}%", $"Pobieram {voice.Percent}%"),
        VoiceState.Listening => this.Pick("Listening", "Słucham"),
        VoiceState.Text when voice.CanSend => this.Pick("Send now", "Wyślij"),
        _ => this.Pick("Talk", "Mów"),
    };

    public string VoiceProblem(string problem) => problem switch
    {
        "microphone" => this.Pick("Allow the microphone in the Mac settings", "Włącz mikrofon w ustawieniach Maca"),
        "no-microphone" => this.Pick("No microphone. Connect one or choose it in Sound", "Brak mikrofonu. Podłącz go lub wybierz w Dźwięku"),
        "download" => this.Pick("Could not download the speech model. Try again", "Nie pobrałem modelu mowy. Spróbuj jeszcze raz"),
        "late" => this.Pick("Microphone was slow. Talk when you see Listening", "Mikrofon ruszył późno. Mów, gdy widzisz Słucham"),
        "no-start" => this.Pick("The microphone did not start. Try again", "Mikrofon się nie włączył. Spróbuj jeszcze raz"),
        "mute" => this.Pick("The microphone is silent. Check it in Sound", "Mikrofon milczy. Sprawdź go w Dźwięku"),
        "silence" => this.Pick("I heard nothing", "Nic nie słychać"),
        "early" => this.Pick("Hold the key and talk", "Przytrzymaj klawisz i mów"),
        "access" => this.Pick("Not sent. Set Local scripts of this agent to Full", "Nie wysłano. Ustaw Lokalne skrypty agenta na Pełny"),
        "limit" => this.Pick("Not sent. Too many messages in this hour", "Nie wysłano. Za dużo wiadomości w tej godzinie"),
        "send" => this.Pick("I do not know if it was sent. Look in the chat", "Nie wiem, czy poszło. Zobacz czat"),
        "system" => this.Pick("Voice needs macOS 26", "Głos wymaga macOS 26"),
        _ => this.Pick("Voice does not work", "Głos nie działa"),
    };

    public string AgentsWithPage => this.Pick("Agents with a page", "Agenci ze stroną");

    /// <summary>The places without an agent, in their own group, so that the group above has only agents.</summary>
    public string FreeSlots => this.Pick("Free places for agents", "Wolne miejsca na agentów");

    public string FreeSlot(int number) => this.Pick($"Free place {number}", $"Wolne miejsce {number}");

    public string OpenChat => this.Pick("Open chat", "Otwórz czat");

    public string Approve => this.Pick("Approve", "Zatwierdź");

    public string Decline => this.Pick("Decline", "Odrzuć");

    public string Answer => this.Pick("Answer", "Odp.");

    /// <summary>Sends the choice whose words are on the keys.</summary>
    public string Send => this.Pick("Send", "Wyślij");

    public string Works => this.Pick("Works for", "Pracuje");

    public string Ended => this.Pick("Ended", "Skończył");

    public string State => this.Pick("State", "Stan");

    public string InQueue => this.Pick("In queue", "W kolejce");

    public string Routines => this.Pick("Routines", "Rutyny");

    public string Yes => this.Pick("yes", "tak");

    public string AnswerInOpenBot => this.Pick("Press Open chat to read all and answer", "Naciśnij Otwórz czat, tam jest całość i odpowiedź");

    public string NeedsBrowser => this.Pick("The agent needs you in its browser. Press Open chat", "Agent potrzebuje Cię w przeglądarce. Naciśnij Otwórz czat");

    public string Name(DetailKind kind) => kind switch
    {
        DetailKind.Command => this.Pick("Command", "Polecenie"),
        DetailKind.Folder => this.Pick("In folder", "W folderze"),
        DetailKind.Place => this.Pick("Change in", "Zmiana w"),
        DetailKind.Reason => this.Pick("Why", "Powód"),
        DetailKind.Reads => this.Pick("Wants to read", "Chce czytać"),
        DetailKind.Writes => this.Pick("Wants to write", "Chce pisać w"),
        DetailKind.Network => this.Pick("Wants internet", "Chce internet"),
        _ => this.Pick("Question", "Pytanie"),
    };

    public string OnKey(SendOutcome outcome) => outcome switch
    {
        SendOutcome.Sending => this.Pick("Sending", "Wysyłam"),
        SendOutcome.Sent => this.Pick("Sent", "Wysłano"),
        SendOutcome.Expired => this.Pick("Expired", "Nieaktualne"),
        SendOutcome.NotAllowed => this.Pick("Use chat", "Użyj czatu"),
        _ => this.Pick("Check chat", "Zobacz czat"),
    };

    public string AgentsGroup => this.Pick("Agents", "Agenci");

    /// <summary>The key that shows which agents wait for the user.</summary>
    public string WhoWaits => this.Pick("Who waits", "Kto czeka");

    /// <summary>The band of that key. Only when the plugin is sure, it says that nobody waits.</summary>
    public string OnKey(WaitingView waiting) =>
        waiting.Problem == Problem.Checking ? this.OnKey(AgentStatus.Checking)
        : waiting.Problem != Problem.None ? this.OnKey(waiting.Problem)
        : waiting.Agents.Count == 1 ? this.OnKey(waiting.Agents[0])
        : waiting.Agents.Count > 1 ? this.Pick("Waiting", "Czekają")
        : waiting.Sure ? this.Pick("Nobody waits", "Nikt nie czeka") : this.OnKey(AgentStatus.Unknown);

    /// <summary>Under "nobody waits": the plugin knows only the agents with local scripts.</summary>
    public string OfAgents(int count) => this.Pick(count == 1 ? "of 1 agent" : $"of {count} agents", count == 1 ? "z 1 agenta" : $"z {count} agentów");

    /// <summary>The band of an agent key that does not move.</summary>
    public string OnKey(AgentView view) => view.Age ?? (view.Status != AgentStatus.NeedsPerson ? this.OnKey(view.Status) : view.Asks switch
    {
        RequestKind.Approval => this.Pick("Approval", "Zgoda"),
        RequestKind.Question or RequestKind.OnlyInOpenBot => this.Pick("Question", "Pytanie"),
        RequestKind.Browser => this.Pick("Browser", "Przeglądarka"),
        _ => this.OnKey(view.Status),
    });

    public string ViewOnlyGroup => this.Pick("Agents, view only", "Agenci, tylko podgląd");

    public string NoAccessGroup => this.Pick("Agents without access", "Agenci bez dostępu");

    /// <summary>The one entry in the agent list while there are no agents.</summary>
    public string NoAgentsYet => this.Pick("No agents yet: turn on Local scripts", "Brak agentów: włącz Lokalne skrypty");

    public string OnKey(AgentStatus status) => status switch
    {
        AgentStatus.UnsupportedProcessor => this.Pick("Intel Mac", "Mac z Intelem"),
        AgentStatus.Offline => this.Pick("Offline", "Offline"),
        AgentStatus.NoAnswer => this.Pick("No answer", "Nie działa"),
        AgentStatus.NoAccess => this.Pick("No access", "Brak dostępu"),
        AgentStatus.OldOpenBot => this.Pick("Update app", "Zaktualizuj"),
        AgentStatus.Unknown => this.Pick("No data", "Brak danych"),
        AgentStatus.Ready => this.Pick("Ready", "Gotowy"),
        AgentStatus.Queued => this.Pick("Queued", "W kolejce"),
        AgentStatus.Working => this.Pick("Working", "Pracuje"),
        AgentStatus.NeedsPerson => this.Pick("Your turn", "Twój ruch"),
        _ => this.Pick("Checking", "Sprawdzam"),
    };

    public string Shape(string shape) => shape switch
    {
        "capsule" => this.Pick("Capsule", "Kapsuła"),
        "cloud" => this.Pick("Cloud", "Chmurka"),
        "diamond" => this.Pick("Diamond", "Romb"),
        "triangle" => this.Pick("Triangle", "Trójkąt"),
        "circle" => this.Pick("Circle", "Koło"),
        "square" => this.Pick("Square", "Kwadrat"),
        "hexagon" => this.Pick("Hexagon", "Sześciokąt"),
        "pentagon" => this.Pick("Pentagon", "Pięciokąt"),
        "pebble" => this.Pick("Pebble", "Kamyk"),
        "squircle" => this.Pick("Cushion", "Poduszka"),
        _ => shape,
    };

    public string Colour(string colour) => colour switch
    {
        "violet" => this.Pick("Violet", "Fiolet"),
        "green" => this.Pick("Green", "Zieleń"),
        "orange" => this.Pick("Orange", "Pomarańcz"),
        "blue" => this.Pick("Blue", "Błękit"),
        "red" => this.Pick("Red", "Czerwień"),
        "pink" => this.Pick("Pink", "Róż"),
        "turquoise" => this.Pick("Turquoise", "Turkus"),
        "amber" => this.Pick("Amber", "Bursztyn"),
        _ => colour,
    };

    /// <summary>The state on the "Show OpenBot" key. Empty when all is well.</summary>
    public string OnKey(Problem problem) => problem switch
    {
        Problem.UnsupportedProcessor => this.OnKey(AgentStatus.UnsupportedProcessor),
        Problem.Offline => this.OnKey(AgentStatus.Offline),
        Problem.NoAgents => this.Pick("No agents", "Brak agentów"),
        Problem.NoAnswer => this.OnKey(AgentStatus.NoAnswer),
        Problem.OldOpenBot => this.OnKey(AgentStatus.OldOpenBot),
        _ => string.Empty,
    };

    /// <summary>The message in Options+. Null when all is well.</summary>
    public string? InOptions(Problem problem) => problem switch
    {
        Problem.UnsupportedProcessor => this.Pick(
            "Agent Keys needs a Mac with an Apple processor (M1 or newer). Intel Macs are not supported yet.",
            "Agent Keys wymaga Maca z procesorem Apple (M1 lub nowszym). Maki z procesorem Intel nie są jeszcze obsługiwane."),
        Problem.Offline => this.Pick(
            "No connection with OpenBot. Start OpenBot, and turn on \"Local scripts\" in the settings of each agent that you want on a key.",
            "Brak połączenia z OpenBotem. Uruchom OpenBot i włącz „Lokalne skrypty” w ustawieniach każdego agenta, którego chcesz mieć na klawiszu."),
        Problem.NoAgents => this.Pick(
            "No agents to show. In OpenBot, open the settings of an agent and turn on \"Local scripts\".",
            "Nie ma agentów do pokazania. W OpenBocie otwórz ustawienia agenta i włącz „Lokalne skrypty”."),
        Problem.NoAnswer => this.Pick(
            "OpenBot does not answer. Start it, or quit it and start it again.",
            "OpenBot nie odpowiada. Uruchom go albo zamknij i uruchom ponownie."),
        Problem.OldOpenBot => this.Pick(
            $"This OpenBot is too old for Agent Keys. Update OpenBot to {KeypadEngine.OldestOpenBot} or newer. Already updated? Quit OpenBot and start it again.",
            $"Ten OpenBot jest za stary dla Agent Keys. Zaktualizuj OpenBot do wersji {KeypadEngine.OldestOpenBot} lub nowszej. Masz już nową? Zamknij OpenBot i uruchom go ponownie."),
        _ => null,
    };

    /// <summary>Short time: "&lt;1m", "47m", "3h", "2d".</summary>
    public static string Age(TimeSpan age) =>
        age.TotalMinutes < 1 ? "<1m" : age.TotalHours < 1 ? $"{(int)age.TotalMinutes}m" : age.TotalDays < 1 ? $"{(int)age.TotalHours}h" : $"{(int)age.TotalDays}d";

    /// <summary>The same for the work that goes on, next to the dots: "&lt;1 min", "47 min", "3 h", "2 d". The same in both languages.</summary>
    public static string Lasts(TimeSpan time) =>
        time.TotalMinutes < 1 ? "<1 min" : time.TotalHours < 1 ? $"{(int)time.TotalMinutes} min" : time.TotalDays < 1 ? $"{(int)time.TotalHours} h" : $"{(int)time.TotalDays} d";

    private string Pick(string english, string polish) => this._polish ? polish : english;
}

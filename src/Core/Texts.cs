#nullable enable
namespace AgentKeys.Core;

/// <summary>What stops the whole plugin, or None.</summary>
public enum Problem
{
    None,

    /// <summary>The first check has not ended yet.</summary>
    Checking,
    UnsupportedProcessor,
    OpenBotOff,

    /// <summary>OpenBot runs, but "Local scripts" is off for all agents.</summary>
    NoAgents,

    /// <summary>OpenBot runs, but its local interface does not answer.</summary>
    NoConnection,

    /// <summary>OpenBot works with the plugin, but a press cannot open a chat.</summary>
    OldOpenBot,
}

public enum AgentStatus
{
    Checking,
    UnsupportedProcessor,
    OpenBotOff,
    NoConnection,

    /// <summary>"Local scripts" is off for this agent, or the agent was deleted.</summary>
    NoAccess,
    OldOpenBot,

    /// <summary>Nothing waits for the user and no work is visible.</summary>
    Idle,
    Working,
    NeedsPerson,
}

/// <summary>One agent key. Age is the time since the plugin saw the agent stop working, or null.</summary>
public sealed record AgentView(string Id, string Name, AgentStatus Status, string? Age = null);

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

    public string AgentsGroup => this.Pick("Agents", "Agenci");

    public string NoAccessGroup => this.Pick("Agents without access", "Agenci bez dostępu");

    /// <summary>The one entry in the agent list while there are no agents.</summary>
    public string NoAgentsYet => this.Pick("No agents yet: turn on Local scripts", "Brak agentów: włącz Lokalne skrypty");

    public string OnKey(AgentStatus status) => status switch
    {
        AgentStatus.UnsupportedProcessor => this.Pick("Intel Mac", "Mac z Intelem"),
        AgentStatus.OpenBotOff => this.Pick("OpenBot off", "OpenBot wył."),
        AgentStatus.NoConnection => this.Pick("No answer", "Nie działa"),
        AgentStatus.NoAccess => this.Pick("No access", "Brak dostępu"),
        AgentStatus.OldOpenBot => this.Pick("Update app", "Zaktualizuj"),
        AgentStatus.Idle => this.Pick("Not waiting", "Nie czeka"),
        AgentStatus.Working => this.Pick("Working", "Pracuje"),
        AgentStatus.NeedsPerson => this.Pick("Your turn", "Twój ruch"),
        _ => this.Pick("Checking", "Sprawdzam"),
    };

    /// <summary>The state on the "Show OpenBot" key. Empty when all is well.</summary>
    public string OnKey(Problem problem) => problem switch
    {
        Problem.UnsupportedProcessor => this.OnKey(AgentStatus.UnsupportedProcessor),
        Problem.OpenBotOff => this.Pick("Off", "Wyłączony"),
        Problem.NoAgents => this.Pick("No agents", "Brak agentów"),
        Problem.NoConnection => this.OnKey(AgentStatus.NoConnection),
        Problem.OldOpenBot => this.OnKey(AgentStatus.OldOpenBot),
        _ => string.Empty,
    };

    /// <summary>The message in Options+. Null when all is well.</summary>
    public string? InOptions(Problem problem, Version? version = null) => problem switch
    {
        Problem.UnsupportedProcessor => this.Pick(
            "Agent Keys needs a Mac with an Apple processor (M1 or newer). Intel Macs are not supported yet.",
            "Agent Keys wymaga Maca z procesorem Apple (M1 lub nowszym). Maki z procesorem Intel nie są jeszcze obsługiwane."),
        Problem.OpenBotOff => this.Pick(
            "OpenBot is not running. Start OpenBot, then turn on \"Local scripts\" in the settings of each agent that you want on a key.",
            "OpenBot nie jest uruchomiony. Uruchom OpenBot, a potem włącz „Lokalne skrypty” w ustawieniach każdego agenta, którego chcesz mieć na klawiszu."),
        Problem.NoAgents => this.Pick(
            "No agents to show. In OpenBot, open the settings of an agent and turn on \"Local scripts\".",
            "Nie ma agentów do pokazania. W OpenBocie otwórz ustawienia agenta i włącz „Lokalne skrypty”."),
        Problem.NoConnection => this.Pick(
            "OpenBot is running but does not answer. Quit OpenBot and start it again.",
            "OpenBot działa, ale nie odpowiada. Zamknij OpenBot i uruchom go ponownie."),
        Problem.OldOpenBot => this.Pick(
            $"OpenBot {version} is too old to open a chat from a key. Update OpenBot to {KeypadEngine.OldestOpenBot} or newer.",
            $"OpenBot {version} jest za stary, żeby otworzyć czat z klawisza. Zaktualizuj OpenBot do wersji {KeypadEngine.OldestOpenBot} lub nowszej."),
        _ => null,
    };

    /// <summary>Short time: "&lt;1m", "47m", "3h", "2d".</summary>
    public static string Age(TimeSpan age) =>
        age.TotalMinutes < 1 ? "<1m" : age.TotalHours < 1 ? $"{(int)age.TotalMinutes}m" : age.TotalDays < 1 ? $"{(int)age.TotalHours}h" : $"{(int)age.TotalDays}d";

    private string Pick(string english, string polish) => this._polish ? polish : english;
}

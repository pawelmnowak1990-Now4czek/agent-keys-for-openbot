#nullable enable
namespace AgentKeys.Core;

using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>OpenBot did not give an answer that the plugin can use.</summary>
public sealed class OpenBotException(string message) : Exception(message);

public sealed record Agent(string Id, string Name);

/// <summary>What OpenBot says that an agent does.</summary>
public enum AgentActivity
{
    /// <summary>No status in the answer: OpenBot is older than <see cref="KeypadEngine.OldestOpenBot"/>.</summary>
    Missing,

    /// <summary>A status that this version of the plugin does not know.</summary>
    Unknown,
    Ready,
    Queued,
    Working,
    NeedsPerson,
}

/// <summary>
/// InTurn: the agent has started a task and has not ended it, also while it waits for the user.
/// ViewOnly: from OpenBot 0.98, the user can let programs see the state of an agent, and nothing more.
/// </summary>
public sealed record ListedAgent(Agent Agent, AgentActivity Activity, bool InTurn, DateTime? Started = null, int Queued = 0, int Routines = 0, bool ViewOnly = false, string? AvatarVersion = null);

public enum SendOutcome
{
    Sending,
    Sent,

    /// <summary>The request is gone: answered in OpenBot, or the agent stopped.</summary>
    Expired,

    /// <summary>Only the user can answer this one, in OpenBot.</summary>
    NotAllowed,

    /// <summary>OpenBot takes only so many messages in an hour.</summary>
    Limit,

    /// <summary>No clear answer from OpenBot, so the user must look there. It is not sent again.</summary>
    Unclear,
}

/// <summary>
/// OpenBot's local interface. It reads the agents and what they ask. It sends two things: the answer to such a request,
/// after a press on a key, and the words that the user spoke while a key was down.
/// It sees only the agents for which the user turned on "Local scripts" in OpenBot.
/// </summary>
public sealed partial class OpenBotClient : IDisposable
{
    private readonly IConnectionSource _source;
    private readonly HttpClient _http;

    /// <summary>More agents than this are left out, so a broken answer cannot slow down the Logi service.</summary>
    public const int MaxAgents = 500;

    private const int MaxNameLength = 80;

    public OpenBotClient(IConnectionSource source, TimeSpan? timeout = null)
    {
        this._source = source;

        // No proxy and no redirects: the token must not leave this computer.
        this._http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false, MaxConnectionsPerServer = 1 })
        {
            Timeout = timeout ?? TimeSpan.FromSeconds(10),
            MaxResponseContentBufferSize = 8 * 1024 * 1024,
        };
    }

    public void Dispose() => this._http.Dispose();

    public async Task<IReadOnlyList<ListedAgent>> ListAgentsAsync(CancellationToken ct = default)
    {
        var data = await this.GetAsync("/v1/agents", ct).ConfigureAwait(false);
        if (data.ValueKind != JsonValueKind.Array)
        {
            throw new OpenBotException("The agent list has an unknown format.");
        }

        var agents = new List<ListedAgent>();
        var ids = new HashSet<string>();
        foreach (var item in data.EnumerateArray())
        {
            if (agents.Count == MaxAgents)
            {
                break;
            }

            if (Text(item, "id") is { } id && ChatLink.IsValidId(id) && ids.Add(id))
            {
                var activity = Text(item, "status") switch
                {
                    null => AgentActivity.Missing,
                    "ready" => AgentActivity.Ready,
                    "queued" => AgentActivity.Queued,
                    "working" => AgentActivity.Working,
                    "needs-person" => AgentActivity.NeedsPerson,
                    _ => AgentActivity.Unknown,
                };
                var started = DateTime.TryParse(Text(item, "turnStartedAt"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var time) ? time : (DateTime?)null;
                var queued = item.TryGetProperty("queuedMessages", out var count) && count.ValueKind == JsonValueKind.Number && count.TryGetInt32(out var number) ? Math.Max(0, number) : 0;
                var routines = item.TryGetProperty("routines", out var list) && list.ValueKind == JsonValueKind.Array ? list.GetArrayLength() : 0;
                agents.Add(new ListedAgent(new Agent(id, CleanName(Text(item, "name"), id)), activity, activity == AgentActivity.Working || Text(item, "turnStartedAt") is not null, started, queued, routines, Text(item, "access") == "view", Text(item, "avatarVersion") is { Length: > 0 and <= 128 } version ? version : null));
            }
        }

        return agents;
    }

    /// <summary>The avatar that the agent has in OpenBot, from version 0.97. Null when OpenBot gives no picture that a key can show.</summary>
    public async Task<Portrait?> AvatarAsync(string agentId, string version, CancellationToken ct = default)
    {
        var pictures = new Dictionary<int, byte[]>();
        foreach (var side in Portrait.Sides)
        {
            var data = await this.GetAsync($"{PathOf(agentId)}/avatar?size={side}", content => content.ReadAsByteArrayAsync(ct), ct).ConfigureAwait(false);
            if (!Portrait.IsPicture(data, side))
            {
                return null;
            }

            pictures[side] = data;
        }

        return new Portrait(version, pictures);
    }

    /// <summary>What this agent asks the user now.</summary>
    public async Task<IReadOnlyList<PendingRequest>> PendingAsync(string agentId, CancellationToken ct = default) =>
        PendingRequest.Parse(agentId, await this.GetAsync($"{PathOf(agentId)}/pending", ct).ConfigureAwait(false));

    /// <summary>
    /// Sends the words that the user spoke. OpenBot takes a message with the same key only once, so after no clear answer it is
    /// safe to try one more time.
    /// </summary>
    public async Task<SendOutcome> SendMessageAsync(string agentId, string text, CancellationToken ct = default)
    {
        var path = PathOf(agentId) + "/messages";
        var body = JsonSerializer.Serialize(new { text, clientMessageId = $"agent-keys-{Guid.NewGuid():N}" });
        var outcome = SendOutcome.Unclear;
        for (var i = 0; i < 2 && outcome == SendOutcome.Unclear && this._source.Read() is { } target; i++)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, target.Url + path) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
            message.Headers.TryAddWithoutValidation("Authorization", $"Bearer {target.Token}");
            try
            {
                using var reply = await this._http.SendAsync(message, ct).ConfigureAwait(false);
                outcome = (int)reply.StatusCode switch { 200 or 202 => SendOutcome.Sent, 403 or 404 => SendOutcome.NotAllowed, 429 => SendOutcome.Limit, _ => SendOutcome.Unclear };
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
            {
                ct.ThrowIfCancellationRequested();
            }
        }

        return outcome;
    }

    /// <summary>Sends the answer of the user. For a question, the label of the choice; for an approval, yes or no.</summary>
    public async Task<SendOutcome> AnswerAsync(PendingRequest request, bool accept, string? choice, CancellationToken ct = default)
    {
        var id = Uri.EscapeDataString(request.Id);
        var (path, body) = request.Kind == RequestKind.Approval
            ? ($"approvals/{id}/respond", JsonSerializer.Serialize(new { decision = accept ? "accept" : "decline" }))
            : ($"prompts/{id}/answer", JsonSerializer.Serialize(new { answers = new Dictionary<string, string[]> { [request.QuestionId] = [choice!] } }));
        var target = this._source.Read();
        for (var again = true; target is not null; again = false)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, $"{target.Url}{PathOf(request.AgentId)}/{path}") { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
            message.Headers.TryAddWithoutValidation("Authorization", $"Bearer {target.Token}");
            try
            {
                using var reply = await this._http.SendAsync(message, ct).ConfigureAwait(false);
                switch ((int)reply.StatusCode)
                {
                    case 200: return SendOutcome.Sent;
                    case 403: return SendOutcome.NotAllowed;
                    case 404 or 409: return SendOutcome.Expired;
                    case 401 when again && this._source.Read() is { } next && next != target:
                        // OpenBot refused the old token and did nothing, so one more try is safe.
                        target = next;
                        continue;
                }
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
            {
            }

            return SendOutcome.Unclear;
        }

        return SendOutcome.Unclear;
    }

    private static string PathOf(string agentId) =>
        ChatLink.IsValidId(agentId) && agentId.Trim('.').Length > 0 ? $"/v1/agents/{agentId}" : throw new OpenBotException("This agent id cannot be used.");

    /// <summary>
    /// One line of at most 80 characters, without control characters and without marks that change the direction of the text:
    /// those could make a name look like the name of another agent. An agent without a name gets the start of its id.
    /// </summary>
    public static string CleanName(string? name, string id)
    {
        var clean = Spaces().Replace(Directions().Replace(name ?? string.Empty, string.Empty), " ").Trim();
        var letters = new System.Globalization.StringInfo(clean);
        if (letters.LengthInTextElements > MaxNameLength)
        {
            clean = letters.SubstringByTextElements(0, MaxNameLength).TrimEnd() + "…";
        }

        return clean.Length > 0 ? clean : id[..Math.Min(id.Length, 14)];
    }

    /// <summary>The spoken text: one line, without control characters and marks that turn the text.</summary>
    public static string CleanLines(string text) => Spaces().Replace(Directions().Replace(text, string.Empty), " ").Trim();

    [GeneratedRegex(@"[\s\p{Cc}]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"[\u061C\u200E\u200F\u202A-\u202E\u2066-\u2069\uFEFF]")]
    private static partial Regex Directions();

    private static string? Text(JsonElement data, string name) =>
        data.ValueKind == JsonValueKind.Object && data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private Task<JsonElement> GetAsync(string path, CancellationToken ct) =>
        this.GetAsync(path, async content =>
        {
            using var document = JsonDocument.Parse(await content.ReadAsStringAsync(ct).ConfigureAwait(false));
            return document.RootElement.Clone();
        }, ct);

    /// <summary>
    /// OpenBot makes a new address and token at each start. So the files are read before each request: the token never goes
    /// to an old address that another program has now. When the files change during a request, it is repeated once.
    /// </summary>
    private async Task<T> GetAsync<T>(string path, Func<HttpContent, Task<T>> read, CancellationToken ct)
    {
        var target = this._source.Read() ?? throw new OpenBotException("No connection files with a local address.");
        for (var again = true; ; again = false)
        {
            string problem;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, target.Url + path);
                request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {target.Token}");
                using var reply = await this._http.SendAsync(request, ct).ConfigureAwait(false);
                if (reply.IsSuccessStatusCode)
                {
                    return await read(reply.Content).ConfigureAwait(false);
                }

                problem = $"HTTP {(int)reply.StatusCode}";
                if ((int)reply.StatusCode != 401)
                {
                    throw new OpenBotException(problem);
                }
            }
            catch (JsonException)
            {
                throw new OpenBotException("The answer is not JSON.");
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
            {
                ct.ThrowIfCancellationRequested();
                problem = "no answer";
            }

            var next = again ? this._source.Read() : null;
            if (next is null || next == target)
            {
                throw new OpenBotException(problem);
            }

            target = next;
        }
    }
}

/// <summary>The link that opens an agent's chat in OpenBot on this Mac.</summary>
public static class ChatLink
{
    /// <summary>The ids that OpenBot accepts in a link: letters, digits and . _ : - (at most 128).</summary>
    public static bool IsValidId(string id) =>
        id.Length is > 0 and <= 128 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ':' or '-');

    public static string? For(string agentId) => IsValidId(agentId) ? $"openbot://chat/local/{agentId}" : null;
}

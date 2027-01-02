#nullable enable
namespace AgentKeys.Core;

using System.Globalization;
using System.Text.Json;

public enum RequestKind
{
    /// <summary>The agent wants to do something: approve or decline.</summary>
    Approval,

    /// <summary>One question with choices.</summary>
    Question,

    /// <summary>The agent needs the user in its browser.</summary>
    Browser,

    /// <summary>A question that only OpenBot itself can show or answer.</summary>
    OnlyInOpenBot,
}

public enum DetailKind
{
    Command,
    Folder,
    Place,
    Reason,
    Reads,
    Writes,
    Network,
    Question,
}

/// <summary>Title: the agent's own title of a question. Without it, the key shows the name of the kind.</summary>
public sealed record Detail(DetailKind Kind, string Text, string Title = "");

/// <summary>Label is what OpenBot expects as the answer. Shown is the same without emoji, which a key cannot draw.</summary>
public sealed record Choice(string Label, string Shown, string Description);

/// <summary>
/// Something that an agent asks the user. CanAnswer is false when a key cannot show all of it, or when the answer needs
/// more than one press on a choice: then the user answers in OpenBot. Nobody should approve what they cannot read.
/// </summary>
public sealed record PendingRequest(string AgentId, string Id, RequestKind Kind, bool CanAnswer, IReadOnlyList<Detail> Details, string QuestionId, IReadOnlyList<Choice> Choices)
{
    /// <summary>A question that does not stop the agent: it goes on without the answer.</summary>
    public bool IsDetached { get; init; }

    private static readonly HashSet<string> ApprovalFields = ["requestId", "agentId", "threadId", "turnId", "kind", "command", "cwd", "reason", "grantRoot", "permissions"];
    private static readonly HashSet<string> QuestionFields = ["id", "header", "question", "detail", "options", "multiSelect", "detached"];

    /// <summary>The same request with the same words. A record compares lists only by reference.</summary>
    public bool SameAs(PendingRequest? other) =>
        other is not null && (this.AgentId, this.Id, this.Kind, this.CanAnswer, this.QuestionId) == (other.AgentId, other.Id, other.Kind, other.CanAnswer, other.QuestionId)
        && this.Details.SequenceEqual(other.Details) && this.Choices.SequenceEqual(other.Choices);

    /// <summary>The answer of GET /v1/agents/:agentId/pending. The requests that stop the agent come first.</summary>
    public static IReadOnlyList<PendingRequest> Parse(string agentId, JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object)
        {
            throw new OpenBotException("The pending requests have an unknown format.");
        }

        var prompts = Items(data, "prompts").ToArray();
        return
        [
            .. Items(data, "approvals").Select(item => Approval(agentId, item)),
            .. prompts.Where(item => !Detached(item)).Select(item => Prompt(agentId, item)),
            .. Items(data, "browserTakeovers").Select(item => new PendingRequest(agentId, IdOf(item), RequestKind.Browser, false, [], string.Empty, [])),
            .. prompts.Where(Detached).Select(item => Prompt(agentId, item) with { IsDetached = true }),
        ];
    }

    private static PendingRequest Approval(string agentId, JsonElement item)
    {
        var details = new List<Detail>();
        void Add(DetailKind kind, string? text)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                details.Add(new Detail(kind, text));
            }
        }

        Add(DetailKind.Command, Text(item, "command"));
        Add(DetailKind.Place, Text(item, "grantRoot"));
        var complete = true;
        if (item.TryGetProperty("permissions", out var permissions) && permissions.ValueKind != JsonValueKind.Null)
        {
            complete = AddPermissions(permissions, Add);
        }

        // Without one of these the user would approve something that the key does not name.
        var named = details.Count > 0;
        Add(DetailKind.Folder, Text(item, "cwd"));
        Add(DetailKind.Reason, Text(item, "reason"));

        // A field that this version does not know can be important, and "truncated" says that a part is missing, so the user reads such a request in OpenBot.
        var known = item.EnumerateObject().All(field => ApprovalFields.Contains(field.Name) || field.Value.ValueKind == JsonValueKind.Null || (field.Name == "truncated" && field.Value.ValueKind == JsonValueKind.False))
            && (Text(item, "kind") is "command" or "file-change" or "permissions");
        var id = IdOf(item);
        return new PendingRequest(agentId, id, RequestKind.Approval, id.Length > 0 && named && complete && known && details.All(detail => KeyText.CanShowAll(detail.Text)), details, string.Empty, []);
    }

    private static bool AddPermissions(JsonElement permissions, Action<DetailKind, string?> add)
    {
        if (permissions.ValueKind != JsonValueKind.Object || !permissions.TryGetProperty("fileSystem", out var files) || files.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        foreach (var (name, kind) in new[] { ("read", DetailKind.Reads), ("write", DetailKind.Writes) })
        {
            add(kind, string.Join('\n', Items(files, name).Select(path => path.ValueKind == JsonValueKind.String ? path.GetString() : path.GetRawText())));
        }

        var network = permissions.TryGetProperty("network", out var value) && value.ValueKind == JsonValueKind.True;
        add(DetailKind.Network, network ? "+" : null);
        return permissions.EnumerateObject().All(field => field.Name is "fileSystem" or "network") && files.EnumerateObject().All(field => field.Name is "read" or "write");
    }

    private static PendingRequest Prompt(string agentId, JsonElement item)
    {
        var id = IdOf(item);
        var questions = Items(item, "questions").ToArray();
        if (True(item, "requiresOpenBot") || questions.Length == 0)
        {
            return new PendingRequest(agentId, id, RequestKind.OnlyInOpenBot, false, [], string.Empty, []);
        }

        var question = questions[0];
        var words = string.Join('\n', new[] { Text(question, "question"), Text(question, "detail") }.Where(text => !string.IsNullOrWhiteSpace(text)));
        var readable = KeyText.Readable(words);
        var choices = Items(question, "options").Select(option => (Label: Text(option, "label") ?? string.Empty, Description: Text(option, "description") ?? string.Empty))
            .Select(option => new Choice(option.Label, KeyText.Readable(option.Label), KeyText.Readable(option.Description))).ToArray();
        var questionId = Text(question, "id") ?? string.Empty;

        // A field that this version does not know can change what the answer means.
        var known = question.EnumerateObject().All(field => QuestionFields.Contains(field.Name) || field.Value.ValueKind == JsonValueKind.Null)
            && Items(question, "options").All(option => option.ValueKind == JsonValueKind.Object && option.EnumerateObject().All(field => field.Name is "label" or "description" || field.Value.ValueKind == JsonValueKind.Null));
        // A key leaves out symbols and emoji. A part that has nothing else would be gone without a trace.
        var gone = new[] { Text(question, "header"), Text(question, "detail") }.Concat(Items(question, "options").Select(option => Text(option, "description")))
            .Any(text => !string.IsNullOrWhiteSpace(text) && KeyText.Readable(text).Length == 0)
            || KeyText.LosesEmoji(Text(question, "question"), atStartIsFine: true) || KeyText.LosesEmoji(Text(question, "header"), atStartIsFine: true) || choices.Any(choice => KeyText.LosesEmoji(choice.Label, atStartIsFine: true)) || KeyText.LosesEmoji(Text(question, "detail")) || Items(question, "options").Any(option => KeyText.LosesEmoji(Text(option, "description")));
        // Without their emoji, two choices can look the same. And OpenBot gets only the label, so two choices with one label are one answer.
        var same = choices.DistinctBy(choice => choice.Shown).Count() < choices.Length || choices.DistinctBy(choice => choice.Label).Count() < choices.Length;
        var simple = known && !gone && KeyText.Readable(Text(question, "question") ?? string.Empty).Length > 0 && questions.Length == 1 && !True(question, "multiSelect") && choices.Length > 0 && choices.All(choice => choice.Shown.Length > 0) && !same && questionId.Length > 0;
        return new PendingRequest(agentId, id, RequestKind.Question, id.Length > 0 && simple, [new Detail(DetailKind.Question, readable, KeyText.Readable(Text(question, "header") ?? string.Empty))], questionId, choices);
    }

    private static bool Detached(JsonElement item) => Items(item, "questions").Any() && Items(item, "questions").All(question => True(question, "detached")) || True(item, "detached");

    private static IEnumerable<JsonElement> Items(JsonElement data, string name) =>
        data.ValueKind == JsonValueKind.Object && data.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().Take(50) : [];

    private static string? Text(JsonElement data, string name) =>
        data.ValueKind == JsonValueKind.Object && data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool True(JsonElement data, string name) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    /// <summary>The id goes back to OpenBot unchanged. An id that would change the path of the request is not used.</summary>
    private static string IdOf(JsonElement item)
    {
        var id = item.ValueKind == JsonValueKind.Object && item.TryGetProperty("requestId", out var value)
            ? value.ValueKind == JsonValueKind.String ? value.GetString()! : value.ValueKind == JsonValueKind.Number ? value.GetRawText() : string.Empty
            : string.Empty;
        return id.Length <= 512 && id.Trim('.').Length > 0 ? id : string.Empty;
    }
}

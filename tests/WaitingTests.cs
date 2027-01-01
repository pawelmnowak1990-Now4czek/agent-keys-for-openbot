namespace AgentKeys.Tests;

using AgentKeys.Core;

public class WaitingTests
{
    private static readonly object Approval = new { requestId = "r1", kind = "command", command = "npm install", cwd = "/Users/ada", reason = "Why" };
    private static readonly object Question = new { requestId = "q1", questions = new[] { new { id = "b", question = "Which?", options = new[] { new { label = "One", description = "" } } } } };
    private static readonly object Secret = new { requestId = "q2", requiresOpenBot = true, questions = Array.Empty<object>() };
    private static readonly object Browser = new { requestId = "b1", requiresOpenBot = true };

    private static object Agent(string id, string status, string access = "full", int queued = 0, string? started = null) => new { id, name = id.ToUpperInvariant(), status, access, queuedMessages = queued, turnStartedAt = started };

    private static string[] Ids(Rig rig) => rig.Engine.Waiting(true).Agents.Select(agent => agent.Id).ToArray();

    private static async Task<string[]> PathsAsync(Rig rig) => (await rig.Mock.RequestsAsync()).Select(request => $"{request.GetProperty("method")} {request.GetProperty("path")}").ToArray();

    [Fact]
    public async Task The_key_shows_who_waits_the_longest_first_and_the_word_for_it()
    {
        using var rig = new Rig();
        rig.Engine.Waiting(true);
        await rig.Mock.PostAsync("/mock/pending", new { a = new { approvals = new[] { Approval } }, c = new { prompts = new[] { Question } } });
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "ready"), Agent("b", "working"), Agent("c", "needs-person") });
        await rig.CheckAsync();
        Assert.Equal(["c"], Ids(rig));
        Assert.Equal("Question", Texts.English.OnKey(rig.Engine.Waiting(true)));

        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person"), Agent("b", "working"), Agent("c", "needs-person") });
        await rig.CheckAsync();
        Assert.Equal(["c", "a"], Ids(rig));
        Assert.Equal("Waiting", Texts.English.OnKey(rig.Engine.Waiting(true)));
        Assert.Equal(["Pytanie", "Zgoda"], rig.Engine.Waiting(true).Agents.Select(Texts.Polish.OnKey));

        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "ready"), Agent("b", "working"), Agent("c", "ready") });
        await rig.CheckAsync();
        var nobody = rig.Engine.Waiting(true);
        Assert.Equal((0, 3, true, "Nikt nie czeka"), (nobody.Agents.Count, nobody.Seen, nobody.Sure, Texts.Polish.OnKey(nobody)));
        Assert.All(await PathsAsync(rig), path => Assert.StartsWith("GET ", path));
    }

    [Fact]
    public async Task Each_kind_of_request_has_its_word_and_a_new_request_changes_it()
    {
        using var rig = new Rig();
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person") });
        rig.Engine.View("a");
        foreach (var (pending, word) in new (object, string)[]
        {
            (new { approvals = new[] { Approval } }, "Approval"), (new { prompts = new[] { Question } }, "Question"), (new { prompts = new[] { Secret } }, "Question"),
            (new { browserTakeovers = new[] { Browser } }, "Browser"), (new { }, "Your turn"),
        })
        {
            await rig.Mock.PostAsync("/mock/pending", new { a = pending });
            await rig.CheckAsync();
            Assert.Equal(word, Texts.English.OnKey(rig.Engine.View("a")));
        }
    }

    [Fact]
    public async Task Agent_with_view_only_waits_too_and_is_not_asked_what_for()
    {
        using var rig = new Rig();
        rig.Engine.Waiting(true);
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person", "view") });
        await rig.CheckAsync();
        Assert.Equal("Your turn", Texts.English.OnKey(rig.Engine.Waiting(true)));
        Assert.Equal(["GET /v1/agents"], await PathsAsync(rig));
    }

    [Fact]
    public async Task Lost_connection_is_never_shown_as_nobody_waits()
    {
        using var rig = new Rig();
        Assert.Equal("Sprawdzam", Texts.Polish.OnKey(rig.Engine.Waiting(true)));
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "ready") });
        await rig.CheckAsync();
        Assert.Equal("Nobody waits", Texts.English.OnKey(rig.Engine.Waiting(true)));

        await rig.Mock.PostAsync("/mock/fail", new { status = 500 });
        await rig.CheckAsync();
        Assert.Equal("No answer", Texts.English.OnKey(rig.Engine.Waiting(true)));
        await rig.Mock.PostAsync("/mock/fail", new { status = 0 });
        await rig.Mock.PostAsync("/mock/agents", Array.Empty<object>());
        await rig.CheckAsync(6);
        Assert.Equal("No agents", Texts.English.OnKey(rig.Engine.Waiting(true)));
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "a status from the future") });
        await rig.CheckAsync();
        Assert.Equal("No data", Texts.English.OnKey(rig.Engine.Waiting(true)));

        rig.Mock.DeleteFiles();
        await rig.CheckAsync();
        Assert.Equal("Offline", Texts.English.OnKey(rig.Engine.Waiting(true)));
    }

    [Fact]
    public async Task When_OpenBot_does_not_say_what_for_the_old_word_goes_away()
    {
        using var rig = new Rig();
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person") });
        await rig.Mock.PostAsync("/mock/pending", new { a = new { approvals = new[] { Approval } } });
        rig.Engine.View("a");
        await rig.CheckAsync();
        Assert.Equal(RequestKind.Approval, rig.Engine.View("a").Asks);
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person", "view") });
        await rig.CheckAsync();
        Assert.Null(rig.Engine.View("a").Asks);
    }

    [Fact]
    public async Task The_key_is_drawn_again_only_after_a_change_and_asks_only_while_it_is_on_the_keypad()
    {
        using var rig = new Rig();
        var drawn = 0;
        rig.Engine.WaitingChanged += () => drawn++;
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "ready") });
        rig.Engine.Waiting(true);
        await rig.CheckAsync();
        Assert.Equal(1, drawn);
        await rig.CheckAsync();
        await rig.CheckAsync();
        Assert.Equal(1, drawn);
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person") });
        await rig.CheckAsync();
        Assert.Equal(2, drawn);

        // The service gets one question before the key drops out. Without an answer, the plugin asks OpenBot seldom again.
        await rig.CheckAsync(60);
        Assert.Equal(3, drawn);
        await rig.CheckAsync(40);
        var before = (await PathsAsync(rig)).Length;
        rig.Engine.Waiting(false);
        await rig.CheckAsync();
        await rig.CheckAsync();
        Assert.Equal(before, (await PathsAsync(rig)).Length);
    }

    [Fact]
    public async Task Many_waiting_agents_all_get_their_word_in_turn()
    {
        using var rig = new Rig();
        rig.Engine.Waiting(true);
        var ids = Enumerable.Range(0, 10).Select(i => $"a{i}").ToArray();
        await rig.Mock.PostAsync("/mock/agents", ids.Select(id => Agent(id, "needs-person")));
        await rig.Mock.PostAsync("/mock/pending", ids.ToDictionary(id => id, _ => (object)new { approvals = new[] { Approval } }));
        for (var i = 0; i < 3; i++)
        {
            await rig.CheckAsync();
        }

        Assert.Equal(ids, Ids(rig));
        Assert.All(rig.Engine.Waiting(true).Agents, agent => Assert.Equal(RequestKind.Approval, agent.Asks));
    }

    [Fact]
    public async Task Working_agent_shows_how_long_and_how_many_messages_wait()
    {
        using var rig = new Rig();
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "working", queued: 2, started: "2030-01-01T11:46:00.000Z"), Agent("b", "working") });
        rig.Engine.View("a");
        await rig.CheckAsync();
        Assert.Equal(("14 min", 2), (rig.Engine.View("a").Works, rig.Engine.View("a").Queued));
        Assert.Null(rig.Engine.View("b").Works);
    }

    [Theory]
    [InlineData(0.5, "<1 min")]
    [InlineData(59.9, "59 min")]
    [InlineData(60, "1 h")]
    [InlineData(1439, "23 h")]
    [InlineData(2900, "2 d")]
    public void Time_of_the_work(double minutes, string text) => Assert.Equal(text, Texts.Lasts(TimeSpan.FromMinutes(minutes)));
}

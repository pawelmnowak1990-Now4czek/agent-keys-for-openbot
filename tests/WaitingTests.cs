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
        await rig.Mock.PostAsync("/mock/pending", new { c = new { prompts = new[] { Question } } });
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "ready"), Agent("b", "working"), Agent("c", "needs-person") });
        await rig.CheckAsync();
        Assert.Equal(["c"], Ids(rig));
        Assert.Equal("Question", Texts.English.OnKey(rig.Engine.Waiting(true)));

        await rig.Mock.PostAsync("/mock/pending", new { a = new { approvals = new[] { Approval } }, c = new { prompts = new[] { Question } } });
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person"), Agent("b", "working"), Agent("c", "needs-person") });
        await rig.CheckAsync();
        Assert.Equal(["c", "a"], Ids(rig));
        Assert.Equal("Waiting", Texts.English.OnKey(rig.Engine.Waiting(true)));
        Assert.Equal(["Pytanie", "Zgoda"], rig.Engine.Waiting(true).Agents.Select(Texts.Polish.OnKey));

        await rig.Mock.PostAsync("/mock/pending", new { });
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
        Assert.Equal(2, drawn); // "Checking", and then that nobody waits
        await rig.CheckAsync();
        await rig.CheckAsync();
        Assert.Equal(2, drawn);
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person") });
        await rig.CheckAsync();
        Assert.Equal(3, drawn);

        // The service gets one question before the key drops out. Without an answer, the plugin asks OpenBot seldom again.
        await rig.CheckAsync(60);
        Assert.Equal(4, drawn);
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
    public async Task A_key_that_comes_back_is_drawn_again_also_when_the_old_state_comes_back()
    {
        // Seen before the key left: no answer. Drawn when it came back: another state. Then again no answer.
        using var rig = new Rig();
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "ready") });
        await rig.Mock.PostAsync("/mock/fail", new { status = 500 });
        rig.Engine.Waiting(true);
        rig.Engine.View("a");
        await rig.CheckAsync();
        await rig.Mock.PostAsync("/mock/fail", new { status = 0 });
        await rig.CheckAsync(200);
        Assert.Equal("Checking", Texts.English.OnKey(rig.Engine.Waiting(true)));
        Assert.Equal(AgentStatus.Ready, rig.Status("a"));

        var drawn = new List<string>();
        rig.Engine.WaitingChanged += () => drawn.Add("who");
        rig.Engine.AgentChanged += drawn.Add;
        await rig.Mock.PostAsync("/mock/fail", new { status = 500 });
        await rig.CheckAsync();
        Assert.Equal("No answer", Texts.English.OnKey(rig.Engine.Waiting(true)));
        Assert.Equal(["a", "who"], drawn.Order());
    }

    [Fact]
    public async Task At_no_moment_of_a_lost_connection_does_the_key_say_that_nobody_waits()
    {
        using var rig = new Rig();
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person") });
        rig.Engine.Waiting(true);
        await rig.CheckAsync();
        var seen = new System.Collections.Concurrent.ConcurrentBag<string>();
        using var stop = new CancellationTokenSource();
        var draw = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                seen.Add(Texts.English.OnKey(rig.Engine.Waiting(true)));
            }
        });
        for (var i = 0; i < 20; i++)
        {
            await rig.Mock.PostAsync("/mock/fail", new { status = i % 2 == 0 ? 500 : 0 });
            await rig.CheckAsync(6);
        }

        stop.Cancel();
        await draw;
        Assert.DoesNotContain("Nobody waits", seen);
    }

    [Fact]
    public async Task A_page_that_nobody_sees_does_not_keep_the_plugin_asking()
    {
        using var rig = new Rig();
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person"), Agent("b", "working") });
        rig.Engine.View("a");
        rig.Engine.View("b");
        await rig.CheckAsync();
        await rig.CheckAsync(95);
        var before = (await PathsAsync(rig)).Length;
        for (var i = 0; i < 5; i++)
        {
            Assert.True(rig.Engine.Works("b"));
            Assert.False(rig.Engine.Works("a"));
            await rig.CheckAsync();
        }

        Assert.Equal(before, (await PathsAsync(rig)).Length);
    }

    [Fact]
    public async Task Slow_answer_about_the_requests_does_not_hold_the_states()
    {
        using var rig = new Rig();
        using var engine = new KeypadEngine(new EngineOptions { Connection = new AutomationFolder(rig.Mock.Folder), System = rig.System, AgentsFile = rig.AgentsFile, Now = () => rig.Now, WhatForTimeout = TimeSpan.FromMilliseconds(200) });
        await rig.Mock.PostAsync("/mock/agents", Enumerable.Range(0, 4).Select(i => Agent($"a{i}", "needs-person")));
        await rig.Mock.PostAsync("/mock/slow-pending", new { ms = 3000 });
        engine.Waiting(true);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await engine.CheckAsync();
        Assert.True(clock.ElapsedMilliseconds < 2000, $"{clock.ElapsedMilliseconds} ms");
        Assert.All(engine.Waiting(true).Agents, agent => Assert.Equal("Your turn", Texts.English.OnKey(agent)));
        await rig.Mock.PostAsync("/mock/slow-pending", new { ms = 0 });
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a0", "ready") });
        rig.Now += TimeSpan.FromSeconds(2);
        await engine.CheckAsync();
        Assert.Equal("Nobody waits", Texts.English.OnKey(engine.Waiting(true)));
    }

    [Fact]
    public async Task When_the_time_is_enough_for_one_agent_the_other_is_the_first_in_the_next_check()
    {
        using var rig = new Rig();
        using var engine = new KeypadEngine(new EngineOptions { Connection = new AutomationFolder(rig.Mock.Folder), System = rig.System, AgentsFile = rig.AgentsFile, Now = () => rig.Now, WhatForTimeout = TimeSpan.FromMilliseconds(1000) });
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person"), Agent("b", "needs-person") });
        await rig.Mock.PostAsync("/mock/pending", new { a = new { approvals = new[] { Approval } }, b = new { approvals = new[] { Approval } } });
        await rig.Mock.PostAsync("/mock/slow-pending", new { ms = 600 });
        engine.Waiting(true);
        await engine.CheckAsync();
        Assert.Equal([RequestKind.Approval, null], engine.Waiting(true).Agents.Select(agent => agent.Asks));
        for (var i = 0; i < 2; i++)
        {
            // From now on, both keep their word in each check.
            rig.Now += TimeSpan.FromSeconds(2);
            await engine.CheckAsync();
            Assert.Equal([RequestKind.Approval, RequestKind.Approval], engine.Waiting(true).Agents.Select(agent => agent.Asks));
        }
    }

    [Fact]
    public async Task Agent_that_was_gone_starts_again_without_its_old_word_and_place()
    {
        using var rig = new Rig();
        rig.Engine.Waiting(true);
        await rig.Mock.PostAsync("/mock/pending", new { a = new { approvals = new[] { Approval } } });
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person"), Agent("b", "ready") });
        await rig.CheckAsync();
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("b", "needs-person") });
        await rig.CheckAsync();
        await rig.Mock.PostAsync("/mock/slow-pending", new { ms = 2500 });
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person"), Agent("b", "needs-person") });
        await rig.CheckAsync();
        Assert.Equal(["b", "a"], Ids(rig));
        Assert.Null(rig.Engine.Waiting(true).Agents[1].Asks);
    }

    private static object Detached(string id = "q") => new { requestId = id, detached = true, questions = new[] { new { id = "b", question = "Which?", options = new[] { new { label = "One", description = "" } } } } };

    [Fact]
    public async Task Open_question_stays_on_the_key_after_the_agent_went_on_until_it_is_answered()
    {
        using var rig = new Rig();
        rig.Engine.Waiting(true);
        await rig.Mock.PostAsync("/mock/pending", new { a = new { prompts = new[] { Question } } });
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person"), Agent("b", "ready") });
        await rig.CheckAsync();
        Assert.Equal(["a"], Ids(rig));

        // After about 10 minutes, OpenBot lets the agent go on.
        var seen = new List<string>();
        rig.Engine.WaitingChanged += () => seen.Add(Texts.English.OnKey(rig.Engine.Waiting(true)));
        await rig.Mock.PostAsync("/mock/pending", new { a = new { prompts = new[] { Detached() } } });
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "ready"), Agent("b", "ready") });
        await rig.CheckAsync();
        Assert.Equal(["a"], Ids(rig));
        Assert.Equal("Question", Texts.English.OnKey(rig.Engine.Waiting(true)));
        Assert.DoesNotContain("Nobody waits", seen);
        Assert.Equal(AgentStatus.Ready, rig.Status("a")); // its own key does not change

        // An agent that stands still comes first.
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "working"), Agent("b", "needs-person") });
        await rig.CheckAsync();
        Assert.Equal(["b", "a"], Ids(rig));

        // From the page of the only one: a press answers, and the key is calm in the next check.
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "ready"), Agent("b", "ready") });
        await rig.CheckAsync();
        var page = new AgentPage(rig.Engine, () => rig.Now, waiting: true);
        page.Reset();
        await page.RefreshAsync();
        rig.Now += TimeSpan.FromSeconds(2);
        await page.PressAsync(page.Keys().Single(key => key.StartsWith("choice|", StringComparison.Ordinal)));
        Assert.Contains("POST /v1/agents/a/prompts/q/answer", await PathsAsync(rig));
        await rig.CheckAsync();
        Assert.Equal("Nobody waits", Texts.English.OnKey(rig.Engine.Waiting(true)));
    }

    [Fact]
    public async Task Nobody_waits_only_after_each_agent_was_asked_and_then_seldom_again()
    {
        using var rig = new Rig();
        rig.Engine.Waiting(true);
        var ids = Enumerable.Range(0, 10).Select(i => $"a{i}").ToArray();
        await rig.Mock.PostAsync("/mock/agents", ids.Select(id => Agent(id, "ready")));
        await rig.CheckAsync();
        Assert.Equal("Checking", Texts.English.OnKey(rig.Engine.Waiting(true)));
        await rig.CheckAsync();
        await rig.CheckAsync();
        Assert.Equal("Nobody waits", Texts.English.OnKey(rig.Engine.Waiting(true)));
        async Task<int> AskedAsync() => (await PathsAsync(rig)).Count(path => path.EndsWith("/pending", StringComparison.Ordinal));
        Assert.Equal(10, await AskedAsync());
        for (var i = 0; i < 5; i++)
        {
            await rig.CheckAsync();
        }

        Assert.Equal(10, await AskedAsync());

        // A new open question of an agent that works shows after the next round.
        await rig.Mock.PostAsync("/mock/pending", new { a7 = new { prompts = new[] { Detached() } } });
        for (var i = 0; i < 10; i++)
        {
            await rig.CheckAsync();
        }

        Assert.Equal(["a7"], Ids(rig));
    }

    [Fact]
    public async Task When_OpenBot_does_not_tell_the_requests_the_key_says_no_data_and_comes_back()
    {
        using var rig = new Rig();
        string Key() => Texts.English.OnKey(rig.Engine.Waiting(true));
        rig.Engine.Waiting(true);
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "ready"), Agent("b", "ready") });
        await rig.Mock.PostAsync("/mock/fail-pending", new[] { "a" });
        await rig.CheckAsync();
        await rig.CheckAsync();
        Assert.Equal("No data", Key());
        await rig.Mock.PostAsync("/mock/fail-pending", Array.Empty<string>());
        await rig.CheckAsync();
        await rig.CheckAsync();
        Assert.Equal("Nobody waits", Key());

        // Also after it was calm, and after a question was open.
        await rig.Mock.PostAsync("/mock/fail-pending", new[] { "a" });
        for (var i = 0; i < 12; i++)
        {
            await rig.CheckAsync();
        }

        Assert.Equal("No data", Key());
        await rig.Mock.PostAsync("/mock/fail-pending", Array.Empty<string>());
        await rig.Mock.PostAsync("/mock/pending", new { a = new { prompts = new[] { Detached() } } });
        await rig.CheckAsync();
        Assert.Equal("Question", Key());
        await rig.Mock.PostAsync("/mock/fail-pending", new[] { "a" });
        await rig.CheckAsync();
        Assert.Equal("No data", Key());
    }

    [Fact]
    public async Task A_key_that_was_away_starts_with_checking_and_not_with_its_old_calm()
    {
        using var rig = new Rig();
        rig.Engine.Waiting(true);
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "ready") });
        await rig.CheckAsync();
        Assert.Equal("Nobody waits", Texts.English.OnKey(rig.Engine.Waiting(true)));
        await rig.CheckAsync(7200);
        Assert.Equal("Checking", Texts.English.OnKey(rig.Engine.Waiting(true)));
        await rig.CheckAsync();
        Assert.Equal("Nobody waits", Texts.English.OnKey(rig.Engine.Waiting(true)));
    }

    [Fact]
    public async Task Slow_answers_and_an_agent_that_always_fails_do_not_hide_another_question()
    {
        using var rig = new Rig();
        using var engine = new KeypadEngine(new EngineOptions { Connection = new AutomationFolder(rig.Mock.Folder), System = rig.System, AgentsFile = rig.AgentsFile, Now = () => rig.Now, WhatForTimeout = TimeSpan.FromMilliseconds(700) });
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "ready"), Agent("b", "ready"), Agent("c", "ready") });
        await rig.Mock.PostAsync("/mock/pending", new { a = new { prompts = new[] { Detached() } }, b = new { prompts = new[] { Detached() } } });
        await rig.Mock.PostAsync("/mock/fail-pending", new[] { "c" });
        await rig.Mock.PostAsync("/mock/slow-pending", new { ms = 400 });
        engine.Waiting(true);
        for (var i = 0; i < 4; i++)
        {
            await engine.CheckAsync();
            rig.Now += TimeSpan.FromSeconds(2);
        }

        Assert.Equal(["a", "b"], engine.Waiting(true).Agents.Select(agent => agent.Id).Order());
    }

    [Fact]
    public async Task A_request_that_is_newer_than_the_list_counts_at_once()
    {
        using var rig = new Rig();
        rig.Engine.Waiting(true);
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "ready") });
        await rig.Mock.PostAsync("/mock/pending", new { a = new { approvals = new[] { Approval } } });
        await rig.CheckAsync();
        Assert.Equal("Approval", Texts.English.OnKey(rig.Engine.Waiting(true)));
    }

    [Fact]
    public async Task Without_the_key_nobody_is_asked_about_open_questions()
    {
        using var rig = new Rig();
        rig.Engine.View("a");
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "ready"), Agent("b", "working") });
        await rig.CheckAsync();
        await rig.CheckAsync();
        Assert.All(await PathsAsync(rig), path => Assert.Equal("GET /v1/agents", path));
    }

    [Fact]
    public async Task Question_that_does_not_stop_the_agent_is_not_what_it_waits_for()
    {
        using var rig = new Rig();
        rig.Engine.View("a");
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person") });
        await rig.Mock.PostAsync("/mock/pending", new { a = new { prompts = new[] { new { requestId = "q", detached = true, questions = new[] { new { id = "b", question = "Which?", detached = true } } } } } });
        await rig.CheckAsync();
        Assert.Equal("Your turn", Texts.English.OnKey(rig.Engine.View("a")));
    }

    private static string[] Kinds(AgentPage page) => page.Keys().Select(key => key.Split('|')[0]).ToArray();

    [Fact]
    public async Task A_press_opens_the_page_of_the_only_one_that_waits_and_one_press_answers()
    {
        using var rig = new Rig();
        await rig.Mock.PostAsync("/mock/pending", new { a = new { prompts = new[] { Question } } });
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person"), Agent("b", "ready") });
        await rig.CheckAsync();
        var page = new AgentPage(rig.Engine, () => rig.Now, waiting: true);
        page.Reset();
        await page.RefreshAsync();
        Assert.Equal(["back", "chat", "text", "choice"], Kinds(page).Where(kind => kind != "empty"));
        rig.Now += TimeSpan.FromSeconds(2);
        await page.PressAsync(page.Keys().Single(key => key.StartsWith("choice|", StringComparison.Ordinal)));
        Assert.Single(await PathsAsync(rig), path => path == "POST /v1/agents/a/prompts/q1/answer");

        // Back: now nobody waits, so the list says it and has all agents.
        rig.Engine.Waiting(onKeypad: true); // as each picture of this page does
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "ready"), Agent("b", "ready") });
        await rig.CheckAsync();
        await page.PressAsync("back|a");
        Assert.Equal(["nobody", "agent|a", "agent|b"], page.Keys());
        Assert.Empty(rig.System.Opened);
    }

    [Theory]
    [InlineData("view")]
    [InlineData("gone")]
    public async Task Old_answer_key_sends_nothing_after_the_user_took_the_access_away(string access)
    {
        using var rig = new Rig();
        await rig.Mock.PostAsync("/mock/pending", new { a = new { approvals = new[] { Approval } } });
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person"), Agent("b", "ready") });
        await rig.CheckAsync();
        var page = new AgentPage(rig.Engine, () => rig.Now, waiting: true);
        page.Reset();
        await page.RefreshAsync();
        rig.Engine.View("a");
        rig.Now += TimeSpan.FromSeconds(2);
        var yes = page.Keys().Single(key => key.StartsWith("yes|", StringComparison.Ordinal));
        await rig.Mock.PostAsync("/mock/agents", access == "view" ? [Agent("a", "needs-person", "view"), Agent("b", "ready")] : new[] { Agent("b", "ready") });
        await rig.CheckAsync();
        Assert.DoesNotContain("yes", Kinds(page));
        await page.PressAsync(yes);
        Assert.All(await PathsAsync(rig), path => Assert.StartsWith("GET ", path));
    }

    [Fact]
    public async Task With_two_that_wait_the_list_has_only_them_and_a_press_opens_a_page()
    {
        using var rig = new Rig();
        await rig.Mock.PostAsync("/mock/pending", new { a = new { approvals = new[] { Approval } }, c = new { prompts = new[] { Question } } });
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person"), Agent("b", "ready"), Agent("c", "needs-person"), Agent("d", "needs-person", "view") });
        await rig.CheckAsync();
        var page = new AgentPage(rig.Engine, () => rig.Now, waiting: true);
        page.Reset();
        Assert.Equal(["agent|a", "agent|c", "agent|d"], page.Keys());
        await page.PressAsync("agent|c");
        Assert.Contains("choice", Kinds(page));
        await page.PressAsync("back|c");
        await page.PressAsync("agent|d");
        Assert.Contains("view", Kinds(page));
        Assert.DoesNotContain("choice", Kinds(page));
        Assert.All(await PathsAsync(rig), path => Assert.StartsWith("GET ", path));
    }

    [Fact]
    public async Task Without_a_connection_the_list_still_opens_and_shows_OpenBot()
    {
        using var rig = new Rig();
        await rig.Mock.PostAsync("/mock/agents", new[] { Agent("a", "needs-person") });
        await rig.CheckAsync();
        rig.Mock.DeleteFiles();
        await rig.CheckAsync();
        var page = new AgentPage(rig.Engine, () => rig.Now, waiting: true);
        page.Reset();
        Assert.Equal(["nobody", "agent|a"], page.Keys());
        Assert.Equal(PageTileKind.Nobody, page.Tile("nobody", Texts.English)!.Kind);
        await page.PressAsync("nobody");
        Assert.Equal([null], rig.System.Opened);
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

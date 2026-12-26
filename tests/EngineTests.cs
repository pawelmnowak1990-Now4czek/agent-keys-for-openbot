namespace AgentKeys.Tests;

using AgentKeys.Core;

public class EngineTests
{
    [Fact]
    public async Task Zero_agents_after_the_files_are_gone()
    {
        // OpenBot deletes its connection files when "Local scripts" is off for all agents.
        using var rig = new Rig();
        rig.Mock.DeleteFiles();
        await rig.CheckAsync();
        Assert.Equal(Problem.Checking, rig.Engine.Problem); // OpenBot may be starting
        await rig.CheckAsync(20);
        Assert.Equal(Problem.NoAgents, rig.Engine.Problem);
        Assert.Empty(rig.Engine.Agents);
        Assert.Empty(await rig.Mock.RequestsAsync());
    }

    [Fact]
    public async Task Zero_agents_as_an_empty_list()
    {
        using var rig = new Rig();
        await rig.CheckAsync();
        Assert.Equal(Problem.NoAgents, rig.Engine.Problem);
        Assert.Empty(rig.Engine.Agents);
    }

    [Fact]
    public async Task One_agent_goes_through_all_states_and_a_press_opens_its_chat()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("agent-1", "Żółta Łódź"));
        var changed = new List<string>();
        rig.Engine.AgentChanged += changed.Add;
        Assert.Equal(AgentStatus.Checking, rig.Status("agent-1"));
        await rig.CheckAsync();
        Assert.Equal(Problem.None, rig.Engine.Problem);
        Assert.Equal(new AgentView("agent-1", "Żółta Łódź", AgentStatus.Idle), rig.Engine.View("agent-1"));
        Assert.Equal(["agent-1"], changed);

        rig.System.Working("agent-1");
        await rig.CheckAsync();
        Assert.Equal(AgentStatus.Working, rig.Status("agent-1"));
        Assert.Equal(["agent-1"], rig.Engine.WorkingAgents());

        await rig.Mock.SetPendingAsync("agent-1", new { approvals = new[] { new { requestId = "a" } } });
        await rig.CheckAsync();
        Assert.Equal(AgentStatus.NeedsPerson, rig.Status("agent-1"));
        Assert.Empty(rig.Engine.WorkingAgents());

        await rig.Mock.SetPendingAsync("agent-1", new { });
        rig.System.Working();
        await rig.CheckAsync();
        Assert.Equal("<1m", rig.Engine.View("agent-1").Age);
        changed.Clear();
        await rig.CheckAsync(10);
        Assert.Empty(changed); // nothing new to draw
        await rig.CheckAsync(60);
        Assert.Equal("1m", rig.Engine.View("agent-1").Age);

        rig.Engine.OpenChat("agent-1");
        rig.Engine.ShowOpenBot();
        Assert.Equal(["openbot://chat/local/agent-1", null], rig.System.Opened);
        Assert.All(await rig.Mock.RequestsAsync(), request => Assert.Equal("GET", request.GetProperty("method").GetString()));
    }

    [Fact]
    public async Task Thirty_agents_keep_their_order_and_only_the_keys_on_the_keypad_are_checked()
    {
        using var rig = new Rig();
        var team = Enumerable.Range(1, 30).Select(i => ($"agent-{i:00}", $"Agent {i}")).ToArray();
        await rig.Mock.SetAgentsAsync(team);
        await rig.CheckAsync();
        Assert.Equal(team.Select(agent => agent.Item1), rig.Engine.Agents.Select(entry => entry.Agent.Id));
        Assert.Single(await rig.Mock.RequestsAsync());
        Assert.Equal(0, rig.System.FolderReads);

        foreach (var id in new[] { "agent-03", "agent-30" })
        {
            rig.Engine.View(id);
        }

        rig.System.Working("agent-03", "agent-04");
        await rig.CheckAsync();
        Assert.Equal(["/v1/agents", "/v1/agents/agent-03/pending", "/v1/agents/agent-30/pending"],
            (await rig.Mock.RequestsAsync()).Select(request => request.GetProperty("path").GetString()));
        Assert.Equal(["agent-03"], rig.Engine.WorkingAgents());
        Assert.Equal(1, rig.System.FolderReads); // one look at the processes for all agents
    }

    [Fact]
    public async Task All_thirty_keys_can_show_their_own_state()
    {
        using var rig = new Rig();
        var ids = Enumerable.Range(1, 30).Select(i => $"agent-{i:00}").ToArray();
        await rig.Mock.SetAgentsAsync(ids.Select(id => (id, "Same name")).ToArray());
        rig.System.Working(ids[..10]);
        await rig.Mock.SetPendingAsync(ids[29], new { approvals = new[] { new { requestId = "a" } } });
        Array.ForEach(ids, id => rig.Engine.View(id));
        await rig.CheckAsync();
        await rig.CheckAsync();
        Assert.Equal(10, ids.Count(id => rig.Status(id) == AgentStatus.Working));
        Assert.Equal(19, ids.Count(id => rig.Status(id) == AgentStatus.Idle));
        Assert.Equal(AgentStatus.NeedsPerson, rig.Status(ids[29]));
    }

    [Fact]
    public async Task OpenBot_off_keeps_the_names_also_after_a_restart_of_the_plugin()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("agent-1", "🦊 Lis"));
        await rig.CheckAsync();
        rig.Mock.DeleteFiles();
        rig.Mock.Stop();
        rig.System.App = new AppState(false, null);
        rig.Engine.View("agent-1");
        await rig.CheckAsync();
        Assert.Equal(Problem.OpenBotOff, rig.Engine.Problem);
        Assert.Equal(AgentStatus.OpenBotOff, rig.Status("agent-1"));

        using var next = rig.NewEngine();
        Assert.Equal("🦊 Lis", next.View("agent-1").Name);
    }

    [Fact]
    public async Task Files_left_by_an_OpenBot_that_crashed_mean_off_and_not_no_answer()
    {
        using var rig = new Rig();
        rig.Mock.Stop();
        rig.System.App = new AppState(false, null);
        await rig.CheckAsync();
        Assert.Equal(Problem.OpenBotOff, rig.Engine.Problem);
        rig.System.App = new AppState(true, null);
        await rig.CheckAsync(11);
        Assert.Equal(Problem.NoConnection, rig.Engine.Problem);
    }

    [Fact]
    public async Task Start_of_OpenBot_is_noticed_without_a_false_no_agents()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("agent-1", "One"));
        var url = File.ReadAllText(Path.Combine(rig.Mock.Folder, "url"));
        var token = rig.Mock.Token;
        rig.Mock.DeleteFiles();
        rig.System.App = new AppState(false, null);
        await rig.CheckAsync(60);
        Assert.Equal(Problem.OpenBotOff, rig.Engine.Problem);
        rig.System.App = new AppState(true, new Version(0, 96, 2));
        await rig.CheckAsync(11);
        Assert.Equal(Problem.Checking, rig.Engine.Problem);
        File.WriteAllText(Path.Combine(rig.Mock.Folder, "url"), url);
        File.WriteAllText(Path.Combine(rig.Mock.Folder, "token"), token);
        await rig.CheckAsync();
        Assert.Equal(Problem.None, rig.Engine.Problem);
    }

    [Fact]
    public async Task Address_on_another_computer_gets_no_request()
    {
        using var rig = new Rig();
        File.WriteAllText(Path.Combine(rig.Mock.Folder, "url"), "http://example.com");
        await rig.CheckAsync();
        Assert.Equal(Problem.NoConnection, rig.Engine.Problem);
        Assert.Empty(await rig.Mock.RequestsAsync());
    }

    [Fact]
    public async Task Agent_that_loses_Local_scripts_shows_no_access_and_comes_back()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("agent-1", "One"), ("agent-2", "Two"));
        rig.Engine.View("agent-2");
        await rig.CheckAsync();
        var lists = 0;
        rig.Engine.AgentsChanged += () => lists++;
        await rig.Mock.SetAgentsAsync(("agent-1", "New name"));
        await rig.CheckAsync(); // the request for agent-2 fails, so the next check gets a new list
        await rig.CheckAsync();
        Assert.Equal(AgentStatus.NoAccess, rig.Status("agent-2"));
        Assert.Equal([(new Agent("agent-1", "New name"), true), (new Agent("agent-2", "Two"), false)], rig.Engine.Agents);
        Assert.Equal(1, lists);
        await rig.Mock.SetAgentsAsync(("agent-1", "New name"), ("agent-2", "Two"));
        await rig.CheckAsync(31);
        Assert.Equal(AgentStatus.Idle, rig.Status("agent-2"));
    }

    [Fact]
    public async Task Old_OpenBot_is_named_but_work_and_your_turn_still_show()
    {
        using var rig = new Rig();
        rig.System.App = new AppState(true, new Version(0, 95, 0));
        await rig.Mock.SetAgentsAsync(("agent-1", "One"));
        rig.Engine.View("agent-1");
        await rig.CheckAsync();
        Assert.Equal(Problem.OldOpenBot, rig.Engine.Problem);
        Assert.Equal(AgentStatus.OldOpenBot, rig.Status("agent-1"));
        Assert.Contains("0.95.0", Texts.English.InOptions(rig.Engine.Problem, rig.Engine.OpenBotVersion));
        rig.System.Working("agent-1");
        await rig.CheckAsync();
        Assert.Equal(AgentStatus.Working, rig.Status("agent-1"));
    }

    [Fact]
    public async Task Unknown_version_is_not_called_old()
    {
        using var rig = new Rig();
        rig.System.App = new AppState(null, null);
        await rig.Mock.SetAgentsAsync(("agent-1", "One"));
        await rig.CheckAsync();
        Assert.Equal(Problem.None, rig.Engine.Problem);
    }

    [Fact]
    public async Task Intel_Mac_gets_a_message_and_nothing_is_checked()
    {
        using var rig = new Rig();
        rig.System.IsSupportedProcessor = false;
        rig.Engine.View("agent-1");
        await rig.CheckAsync();
        Assert.Equal(Problem.UnsupportedProcessor, rig.Engine.Problem);
        Assert.Equal(AgentStatus.UnsupportedProcessor, rig.Status("agent-1"));
        Assert.Empty(await rig.Mock.RequestsAsync());
        Assert.Equal(0, rig.System.FolderReads);
    }

    [Fact]
    public async Task Time_is_shown_only_when_the_plugin_saw_the_end_of_the_work()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("agent-1", "One"));
        rig.System.Working("agent-1");
        rig.Engine.View("agent-1");
        await rig.CheckAsync();
        rig.System.Folders = null; // macOS gives no answer: keep the last state
        await rig.CheckAsync();
        Assert.Equal(AgentStatus.Working, rig.Status("agent-1"));
        rig.System.Working();
        await rig.CheckAsync(60); // the end was some time in the last minute
        Assert.Equal(new AgentView("agent-1", "One", AgentStatus.Idle), rig.Engine.View("agent-1"));
    }

    [Fact]
    public async Task Key_that_left_the_keypad_is_not_checked_after_90_seconds()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("agent-1", "One"));
        rig.Engine.View("agent-1");
        await rig.CheckAsync();
        var asked = 0;
        rig.Engine.AgentChanged += _ => asked++;
        await rig.CheckAsync(60);
        await rig.CheckAsync();
        Assert.Equal(1, asked); // the plugin asks the service once if the key is still there
        await rig.CheckAsync(40);
        var reads = rig.System.FolderReads;
        await rig.CheckAsync();
        Assert.Equal(reads, rig.System.FolderReads);
    }

    [Fact]
    public async Task Log_and_saved_list_have_no_token_and_the_log_has_no_names()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("agent-1", "Private Name"));
        rig.Engine.View("agent-1");
        await rig.CheckAsync();
        rig.Mock.Stop();
        await rig.CheckAsync(31);
        Assert.NotEmpty(rig.Log);
        var log = string.Join('\n', rig.Log);
        Assert.DoesNotContain(rig.Mock.Token, log);
        Assert.DoesNotContain("Private Name", log);
        Assert.DoesNotContain(rig.Mock.Token, File.ReadAllText(rig.AgentsFile));
    }

    [Fact]
    public async Task Broken_saved_list_does_not_stop_the_plugin()
    {
        using var rig = new Rig();
        Directory.CreateDirectory(Path.GetDirectoryName(rig.AgentsFile)!);
        File.WriteAllText(rig.AgentsFile, "[null, {\"Id\":1}");
        using var engine = rig.NewEngine();
        await rig.Mock.SetAgentsAsync(("agent-1", "One"));
        await engine.CheckAsync();
        Assert.Single(engine.Agents);
    }
}

namespace AgentKeys.Tests;

using AgentKeys.Core;

public class EngineTests
{
    private const string Start = "2030-01-01T12:00:00.000Z";

    [Fact]
    public async Task Without_connection_files_the_state_is_offline()
    {
        // OpenBot deletes its files when it stops, and when "Local scripts" is off for all agents.
        using var rig = new Rig();
        Assert.Equal(Problem.Checking, rig.Engine.Problem);
        rig.Mock.DeleteFiles();
        await rig.CheckAsync();
        Assert.Equal(Problem.Offline, rig.Engine.Problem);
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
        const string Name = "Żółta Łódź";
        await rig.Mock.SetStatusAsync("agent-1", Name, "ready");
        var changed = new List<string>();
        rig.Engine.AgentChanged += changed.Add;
        Assert.Equal(AgentStatus.Checking, rig.Status("agent-1"));
        await rig.CheckAsync();
        Assert.Equal(Problem.None, rig.Engine.Problem);
        Assert.Equal(new AgentView("agent-1", Name, AgentStatus.Ready), rig.Engine.View("agent-1") with { Character = null });
        Assert.Equal(["agent-1"], changed);

        await rig.Mock.SetStatusAsync("agent-1", Name, "queued");
        await rig.CheckAsync();
        Assert.Equal(AgentStatus.Queued, rig.Status("agent-1"));

        await rig.Mock.SetStatusAsync("agent-1", Name, "working", Start);
        await rig.CheckAsync();
        Assert.Equal(AgentStatus.Working, rig.Status("agent-1"));
        Assert.Equal(["agent-1"], rig.Engine.WorkingAgents());

        await rig.Mock.SetStatusAsync("agent-1", Name, "needs-person", Start);
        await rig.CheckAsync();
        Assert.Equal(new AgentView("agent-1", Name, AgentStatus.NeedsPerson), rig.Engine.View("agent-1") with { Character = null });
        Assert.Empty(rig.Engine.WorkingAgents());

        await rig.Mock.SetStatusAsync("agent-1", Name, "ready");
        await rig.CheckAsync();
        Assert.Equal("<1m", rig.Engine.View("agent-1").Age);
        changed.Clear();
        await rig.CheckAsync(10);
        Assert.Empty(changed); // nothing new to draw
        await rig.CheckAsync(60);
        Assert.Equal("1m", rig.Engine.View("agent-1").Age);

        await rig.Mock.SetStatusAsync("agent-1", Name, "a status from the future");
        await rig.CheckAsync();
        Assert.Equal(AgentStatus.Unknown, rig.Status("agent-1"));

        rig.Engine.OpenChat("agent-1");
        rig.Engine.ShowOpenBot();
        Assert.Equal(["openbot://chat/local/agent-1", null], rig.System.Opened);

        // Only reads: the list, and once what the agent waits for.
        var requests = (await rig.Mock.RequestsAsync()).Select(request => $"{request.GetProperty("method")} {request.GetProperty("path")}").ToList();
        Assert.True(requests.Remove("GET /v1/agents/agent-1/pending"));
        Assert.All(requests, request => Assert.Equal("GET /v1/agents", request));
    }

    [Fact]
    public async Task Thirty_agents_keep_their_order_and_need_one_request_and_one_for_each_that_waits()
    {
        using var rig = new Rig();
        var team = Enumerable.Range(1, 30).Select(i => new { id = $"agent-{i:00}", name = "Same name", status = i <= 10 ? "working" : i == 30 ? "needs-person" : "ready" }).ToArray();
        await rig.Mock.PostAsync("/mock/agents", team);
        Array.ForEach(team, agent => rig.Engine.View(agent.id));
        await rig.CheckAsync();
        Assert.Equal(team.Select(agent => agent.id), rig.Engine.Agents.Select(entry => entry.Agent.Id));
        Assert.Equal(team[..10].Select(agent => agent.id), rig.Engine.WorkingAgents());
        Assert.Equal(19, team.Count(agent => rig.Status(agent.id) == AgentStatus.Ready));
        Assert.Equal(AgentStatus.NeedsPerson, rig.Status("agent-30"));
        Assert.Equal(["/v1/agents", "/v1/agents/agent-30/pending"], (await rig.Mock.RequestsAsync()).Select(request => request.GetProperty("path").GetString()));
    }

    [Fact]
    public async Task OpenBot_off_keeps_the_names_also_after_a_restart_of_the_plugin()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("agent-1", "🦊 Lis"));
        await rig.CheckAsync();
        rig.Mock.DeleteFiles();
        rig.Mock.Stop();
        rig.Engine.View("agent-1");
        await rig.CheckAsync();
        Assert.Equal(AgentStatus.Offline, rig.Status("agent-1"));

        using var next = rig.NewEngine();
        Assert.Equal("🦊 Lis", next.View("agent-1").Name);
    }

    [Fact]
    public async Task Files_left_by_an_OpenBot_that_crashed_mean_no_answer()
    {
        using var rig = new Rig();
        rig.Mock.Stop();
        await rig.CheckAsync();
        Assert.Equal(Problem.NoAnswer, rig.Engine.Problem);
    }

    [Fact]
    public async Task Start_of_OpenBot_is_noticed_in_the_next_check()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("agent-1", "One"));
        var url = File.ReadAllText(Path.Combine(rig.Mock.Folder, "url"));
        var token = rig.Mock.Token;
        rig.Mock.DeleteFiles();
        await rig.CheckAsync();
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
        Assert.Equal(Problem.NoAnswer, rig.Engine.Problem);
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
        await rig.CheckAsync();
        Assert.Equal(AgentStatus.NoAccess, rig.Status("agent-2"));
        Assert.Equal([(new Agent("agent-1", "New name"), true), (new Agent("agent-2", "Two"), false)], rig.Engine.Agents);
        Assert.Equal(1, lists);
        await rig.Mock.SetAgentsAsync(("agent-1", "New name"), ("agent-2", "Two"));
        await rig.CheckAsync();
        Assert.Equal(AgentStatus.Ready, rig.Status("agent-2"));
    }

    [Fact]
    public async Task Old_OpenBot_without_a_status_is_named()
    {
        using var rig = new Rig();
        await rig.Mock.PostAsync("/mock/old", new { });
        await rig.Mock.SetAgentsAsync(("agent-1", "One"));
        rig.Engine.View("agent-1");
        await rig.CheckAsync();
        Assert.Equal(Problem.OldOpenBot, rig.Engine.Problem);
        Assert.Equal(AgentStatus.OldOpenBot, rig.Status("agent-1"));
        Assert.Contains("0.96.6", Texts.English.InOptions(rig.Engine.Problem));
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
    }

    [Fact]
    public async Task Time_is_shown_only_when_the_plugin_saw_the_end_of_the_work()
    {
        using var rig = new Rig();
        await rig.Mock.SetStatusAsync("agent-1", "One", "working", Start);
        rig.Engine.View("agent-1");
        await rig.CheckAsync();
        await rig.Mock.SetStatusAsync("agent-1", "One", "ready");
        await rig.CheckAsync(60); // the end was some time in the last minute
        Assert.Equal(new AgentView("agent-1", "One", AgentStatus.Ready), rig.Engine.View("agent-1") with { Character = null });
    }

    [Fact]
    public async Task Without_agent_keys_the_list_is_read_every_30_seconds()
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
        Assert.Equal(3, (await rig.Mock.RequestsAsync()).Length);
        await rig.CheckAsync(40); // no answer from the service: the key is gone
        await rig.CheckAsync();
        await rig.CheckAsync();
        Assert.Equal(4, (await rig.Mock.RequestsAsync()).Length);
    }

    [Fact]
    public async Task Log_and_saved_list_have_no_token_and_the_log_has_no_names()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("agent-1", "Private Name"));
        rig.Engine.View("agent-1");
        await rig.CheckAsync();
        rig.Mock.Stop();
        await rig.CheckAsync();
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

    [Fact]
    public async Task Saved_list_is_private_and_does_not_follow_a_link()
    {
        using var rig = new Rig();
        var folder = Path.GetDirectoryName(rig.AgentsFile)!;
        var outside = Path.Combine(rig.Mock.Root, "outside.txt");
        Directory.CreateDirectory(folder);
        File.WriteAllText(outside, "keep");
        File.CreateSymbolicLink(rig.AgentsFile + ".new", outside);
        await rig.Mock.SetAgentsAsync(("agent-1", "One"));
        await rig.CheckAsync();
        Assert.Equal("keep", File.ReadAllText(outside));
        Assert.Contains("agent-1", File.ReadAllText(rig.AgentsFile));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(rig.AgentsFile));
    }

    [Fact]
    public async Task Huge_saved_list_is_not_read()
    {
        using var rig = new Rig();
        Directory.CreateDirectory(Path.GetDirectoryName(rig.AgentsFile)!);
        File.WriteAllText(rig.AgentsFile, "[" + new string(' ', 2 * 1024 * 1024) + "]");
        using var engine = rig.NewEngine();
        Assert.Contains(rig.Log, line => line.Contains("too large"));
        await rig.Mock.SetAgentsAsync(("agent-1", "One"));
        await engine.CheckAsync();
        Assert.Single(engine.Agents);
    }
}

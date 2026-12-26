namespace AgentKeys.Tests;

using AgentKeys.Core;

public class ClientTests
{
    [Theory]
    [InlineData("http://127.0.0.1:5123", true)]
    [InlineData("http://localhost:5123", true)]
    [InlineData("http://[::1]:5123", true)]
    [InlineData("http://192.168.1.10:5123", false)]
    [InlineData("http://0.0.0.0:5123", false)]
    [InlineData("http://example.com", false)]
    [InlineData("http://127.0.0.1.example.com", false)]
    [InlineData("http://127.0.0.1@example.com", false)]
    [InlineData("http://localhost.example.com", false)]
    [InlineData("https://127.0.0.1:5123", false)]
    [InlineData("file:///etc/hosts", false)]
    [InlineData("", false)]
    public void Token_is_used_only_with_an_address_on_this_computer(string url, bool local)
    {
        var folder = Directory.CreateTempSubdirectory("agent-keys-url-").FullName;
        File.WriteAllText(Path.Combine(folder, "url"), url);
        File.WriteAllText(Path.Combine(folder, "token"), "t");
        Assert.Equal(local, new AutomationFolder(folder).Read() is not null);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task A_redirect_is_not_followed()
    {
        using var mock = new Mock();
        using var client = new OpenBotClient(new AutomationFolder(mock.Folder));
        await mock.PostAsync("/mock/fail", new { status = 307 });
        await Assert.ThrowsAsync<OpenBotException>(() => client.ListAgentsAsync());
        Assert.Single(await mock.RequestsAsync());
    }

    [Fact]
    public async Task New_token_after_a_restart_of_OpenBot_is_used_at_once()
    {
        using var mock = new Mock();
        using var client = new OpenBotClient(new AutomationFolder(mock.Folder));
        await client.ListAgentsAsync();
        await mock.PostAsync("/mock/restart", new { });
        await client.ListAgentsAsync();
        Assert.Equal([true, true], (await mock.RequestsAsync()).Select(request => request.GetProperty("authorized").GetBoolean()));
    }

    [Fact]
    public async Task A_wrong_token_is_tried_once_and_is_not_in_the_error()
    {
        using var mock = new Mock();
        File.WriteAllText(Path.Combine(mock.Folder, "token"), "wrong-token");
        using var client = new OpenBotClient(new AutomationFolder(mock.Folder));
        var error = await Assert.ThrowsAsync<OpenBotException>(() => client.ListAgentsAsync());
        Assert.DoesNotContain("wrong-token", error.ToString());
        Assert.DoesNotContain("wrong-token", new AutomationFolder(mock.Folder).Read()!.ToString());
        Assert.Single(await mock.RequestsAsync());
    }

    [Fact]
    public async Task Token_does_not_go_to_an_old_address()
    {
        using var before = new Mock();
        using var after = new Mock();
        using var client = new OpenBotClient(new AutomationFolder(before.Folder));
        await client.ListAgentsAsync();
        foreach (var file in new[] { "url", "token" })
        {
            File.Copy(Path.Combine(after.Folder, file), Path.Combine(before.Folder, file), true);
        }

        await client.ListAgentsAsync();
        Assert.Single(await before.RequestsAsync());
        Assert.Single(await after.RequestsAsync());
    }

    [Theory]
    [InlineData("a\r\nX-Other: b")]
    [InlineData("a\u0000b")]
    public void Token_with_control_characters_is_refused(string token)
    {
        var folder = Directory.CreateTempSubdirectory("agent-keys-token-").FullName;
        File.WriteAllText(Path.Combine(folder, "url"), "http://127.0.0.1:5123");
        File.WriteAllText(Path.Combine(folder, "token"), token);
        Assert.Null(new AutomationFolder(folder).Read());
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task Very_long_names_and_lists_are_cut_and_direction_marks_removed()
    {
        using var mock = new Mock();
        using var client = new OpenBotClient(new AutomationFolder(mock.Folder));
        const string Joined = "\U0001F469\u200D\U0001F680 Eva"; // one emoji of three parts
        await mock.PostAsync("/mock/agents", Enumerable.Range(0, OpenBotClient.MaxAgents + 5).Select(i => new { id = $"a{i}", name = i == 0 ? new string('x', 100_000) : i == 1 ? "\u202EadA\u202C" : Joined }));
        var agents = await client.ListAgentsAsync();
        Assert.Equal(OpenBotClient.MaxAgents, agents.Count);
        Assert.Equal(new string('x', 80) + "…", agents[0].Agent.Name);
        Assert.Equal("adA", agents[1].Agent.Name);
        Assert.Equal(Joined, agents[2].Agent.Name);
    }

    [Fact]
    public async Task Status_of_each_agent_is_read()
    {
        using var mock = new Mock();
        using var client = new OpenBotClient(new AutomationFolder(mock.Folder));
        const string Start = "2030-01-01T12:00:00.000Z";
        await mock.PostAsync("/mock/agents", new object[]
        {
            new { id = "a", name = "a" }, new { id = "b", name = "b", status = "queued" }, new { id = "c", name = "c", status = "working", turnStartedAt = Start },
            new { id = "d", name = "d", status = "needs-person", turnStartedAt = Start }, new { id = "e", name = "e", status = "needs-person" }, new { id = "f", name = "f", status = "dreaming" },
        });
        Assert.Equal(
            [(AgentActivity.Ready, false), (AgentActivity.Queued, false), (AgentActivity.Working, true), (AgentActivity.NeedsPerson, true), (AgentActivity.NeedsPerson, false), (AgentActivity.Unknown, false)],
            (await client.ListAgentsAsync()).Select(listed => (listed.Activity, listed.InTurn)));
    }

    [Fact]
    public async Task Names_become_one_line_and_bad_or_double_ids_are_skipped()
    {
        using var mock = new Mock();
        using var client = new OpenBotClient(new AutomationFolder(mock.Folder));
        await mock.SetAgentsAsync(("agent-1", "  Two\n lines\t"), ("agent-2", "  "), ("bad id/..", "Bad"), ("agent-1", "Double"));
        Assert.Equal([new Agent("agent-1", "Two lines"), new Agent("agent-2", "agent-2")], (await client.ListAgentsAsync()).Select(listed => listed.Agent));
    }

    [Theory]
    [InlineData("agent-00000000-0000-0000-0000-000000000001", "openbot://chat/local/agent-00000000-0000-0000-0000-000000000001")]
    [InlineData("a b", null)]
    [InlineData("a/../b", null)]
    [InlineData("a?thread=1", null)]
    [InlineData("", null)]
    public void Chat_link_is_made_only_from_a_valid_id(string id, string? link) => Assert.Equal(link, ChatLink.For(id));
}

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
    public async Task New_token_after_a_restart_of_OpenBot_is_read_once()
    {
        using var mock = new Mock();
        using var client = new OpenBotClient(new AutomationFolder(mock.Folder));
        await client.ListAgentsAsync();
        await mock.PostAsync("/mock/restart", new { });
        await client.ListAgentsAsync();
        Assert.Equal([true, false, true], (await mock.RequestsAsync()).Select(request => request.GetProperty("authorized").GetBoolean()));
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
    public async Task Only_open_requests_wait_for_the_user()
    {
        using var mock = new Mock();
        using var client = new OpenBotClient(new AutomationFolder(mock.Folder));
        await mock.SetAgentsAsync(("agent-1", "One"));
        Assert.False(await client.NeedsPersonAsync("agent-1"));
        await mock.SetPendingAsync("agent-1", new { prompts = new[] { new { detached = true } } });
        Assert.False(await client.NeedsPersonAsync("agent-1"));
        await mock.SetPendingAsync("agent-1", new { prompts = new object[] { new { detached = true }, new { requestId = "p" } } });
        Assert.True(await client.NeedsPersonAsync("agent-1"));
        await mock.SetPendingAsync("agent-1", new { approvals = new[] { new { requestId = "a" } } });
        Assert.True(await client.NeedsPersonAsync("agent-1"));
        await mock.SetPendingAsync("agent-1", new { browserTakeovers = new[] { new { requestId = "b" } } });
        Assert.True(await client.NeedsPersonAsync("agent-1"));
    }

    [Fact]
    public async Task Names_become_one_line_and_bad_or_double_ids_are_skipped()
    {
        using var mock = new Mock();
        using var client = new OpenBotClient(new AutomationFolder(mock.Folder));
        await mock.SetAgentsAsync(("agent-1", "  Two\n lines\t"), ("agent-2", "  "), ("bad id/..", "Bad"), ("agent-1", "Double"));
        Assert.Equal([new Agent("agent-1", "Two lines"), new Agent("agent-2", "agent-2")], await client.ListAgentsAsync());
    }

    [Theory]
    [InlineData("agent-00000000-0000-0000-0000-000000000001", "openbot://chat/local/agent-00000000-0000-0000-0000-000000000001")]
    [InlineData("a b", null)]
    [InlineData("a/../b", null)]
    [InlineData("a?thread=1", null)]
    [InlineData("", null)]
    public void Chat_link_is_made_only_from_a_valid_id(string id, string? link) => Assert.Equal(link, ChatLink.For(id));
}

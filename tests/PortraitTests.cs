namespace AgentKeys.Tests;

using AgentKeys.Core;

/// <summary>The avatars that the agents have in OpenBot, from version 0.97.</summary>
public class PortraitTests
{
    private static Task Agents(Rig rig, params (string Id, string? Version)[] agents) =>
        rig.Mock.PostAsync("/mock/agents", agents.Select(agent => new { id = agent.Id, name = agent.Id.ToUpperInvariant(), avatarVersion = agent.Version }));

    private static async Task<int> AvatarRequests(Rig rig) => (await rig.Mock.RequestsAsync()).Count(request => request.GetProperty("path").GetString()!.EndsWith("/avatar"));

    [Fact]
    public async Task A_key_shows_the_avatar_from_OpenBot_and_asks_again_only_after_a_change()
    {
        using var rig = new Rig();
        await Agents(rig, ("a", "v1"), ("b", null));
        rig.Engine.View("a");
        var drawn = new List<string>();
        rig.Engine.AgentChanged += drawn.Add;
        await rig.Engine.CheckAsync();
        var first = rig.Engine.View("a").Portrait!;
        Assert.Equal("v1", first.Version);
        Assert.Equal(Portrait.Sides, first.Pictures.Keys.Order());
        Assert.Contains("a", drawn);
        Assert.Null(rig.Engine.View("b").Portrait);
        Assert.NotNull(rig.Engine.View("b").Character);
        Assert.Equal(3, await AvatarRequests(rig));

        rig.Now += KeypadEngine.Tick;
        await rig.Engine.CheckAsync();
        Assert.Equal(3, await AvatarRequests(rig));
        Assert.Same(first, rig.Engine.View("a").Portrait);

        await Agents(rig, ("a", "v2"), ("b", null));
        drawn.Clear();
        rig.Now += KeypadEngine.Tick;
        await rig.Engine.CheckAsync();
        Assert.Equal("v2", rig.Engine.View("a").Portrait!.Version);
        Assert.Contains("a", drawn);
        Assert.Equal(6, await AvatarRequests(rig));
    }

    [Fact]
    public async Task The_choice_of_the_user_stays_until_automatic()
    {
        using var rig = new Rig();
        await Agents(rig, ("a", null), ("b", null));
        await rig.Engine.CheckAsync();
        rig.Engine.Choose("a", Character.Queue[7]);
        await Agents(rig, ("a", "v1"), ("b", "v1"));
        rig.Now += TimeSpan.FromMinutes(1);
        await rig.Engine.CheckAsync();
        Assert.Equal((null, Character.Queue[7]), (rig.Engine.View("a").Portrait, rig.Engine.View("a").Character));
        Assert.NotNull(rig.Engine.View("b").Portrait);

        var picker = new AvatarPicker(rig.Engine);
        Assert.Null(picker.Tile("agent|a", Texts.English)!.Portrait);
        var automatic = picker.Tile("auto|a", Texts.English)!;
        Assert.Equal(("As in OpenBot", false), (automatic.Label, automatic.Selected));
        Assert.NotNull(automatic.Portrait);
        // Nobody sees the character that "b" had before, so it is not marked as taken.
        Assert.Null(rig.Engine.OtherAgentWith(rig.Engine.CharacterOf("b").Character!, "a"));

        picker.Press("auto|a");
        Assert.Equal("v1", rig.Engine.View("a").Portrait!.Version);
        Assert.True(picker.Tile("auto|a", Texts.Polish) is { Selected: true, Label: "Z OpenBota" });
    }

    [Fact]
    public async Task The_avatar_stays_after_a_restart_while_OpenBot_is_off()
    {
        using var rig = new Rig();
        await Agents(rig, ("a:1", "v1"));
        await rig.Engine.CheckAsync();
        rig.Mock.DeleteFiles();
        var picture = rig.Engine.PortraitOf("a:1")!.Pictures[67];
        var folder = Path.Combine(rig.Mock.Root, "data", "avatars");
        Assert.All(Directory.GetFiles(folder), file => Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file)));
        using (var next = rig.NewEngine())
        {
            await next.CheckAsync();
            Assert.Equal(AgentStatus.Offline, next.View("a:1").Status);
            Assert.Equal(picture, next.View("a:1").Portrait!.Pictures[67]);
        }

        // A damaged file is not used.
        File.WriteAllText(Directory.GetFiles(folder)[0], "not a picture");
        using var last = rig.NewEngine();
        Assert.Null(last.PortraitOf("a:1"));
        Assert.NotNull(last.CharacterOf("a:1").Character);
    }

    [Fact]
    public async Task An_answer_that_is_not_the_right_picture_is_not_used_and_not_asked_for_all_the_time()
    {
        using var rig = new Rig();
        await rig.Mock.PostAsync("/mock/avatars", new { a = Convert.ToBase64String("<html>"u8.ToArray()) });
        await Agents(rig, ("a", "v1"));
        rig.Engine.View("a");
        for (var i = 0; i < 5; i++)
        {
            rig.Now += KeypadEngine.Tick;
            await rig.Engine.CheckAsync();
        }

        Assert.Null(rig.Engine.View("a").Portrait);
        Assert.Equal(AgentStatus.Ready, rig.Engine.View("a").Status);
        Assert.Equal(1, await AvatarRequests(rig));

        await rig.Mock.PostAsync("/mock/avatars", new { });
        rig.Now += TimeSpan.FromMinutes(6);
        await rig.Engine.CheckAsync();
        Assert.NotNull(rig.Engine.View("a").Portrait);
    }

    [Fact]
    public async Task A_large_team_gets_its_avatars_step_by_step_and_the_keypad_first()
    {
        using var rig = new Rig();
        await Agents(rig, [.. Enumerable.Range(0, 10).Select(i => ($"agent-{i}", (string?)"v1"))]);
        rig.Engine.View("agent-9");
        await rig.Engine.CheckAsync();
        Assert.NotNull(rig.Engine.PortraitOf("agent-9"));
        Assert.Equal(4, Enumerable.Range(0, 10).Count(i => rig.Engine.PortraitOf($"agent-{i}") is not null));
        for (var i = 0; i < 2; i++)
        {
            rig.Now += KeypadEngine.Tick;
            await rig.Engine.CheckAsync();
        }

        Assert.All(Enumerable.Range(0, 10), i => Assert.NotNull(rig.Engine.PortraitOf($"agent-{i}")));
    }

    [Fact]
    public async Task A_forgotten_agent_leaves_no_pictures()
    {
        using var rig = new Rig();
        await Agents(rig, ("a", "v1"), ("b", null));
        await rig.Engine.CheckAsync();
        Assert.Equal(3, Directory.GetFiles(Path.Combine(rig.Mock.Root, "data", "avatars")).Length);
        await Agents(rig, ("b", null));
        rig.Now += TimeSpan.FromDays(31);
        await rig.Engine.CheckAsync();
        Assert.Empty(Directory.GetFiles(Path.Combine(rig.Mock.Root, "data", "avatars")));
    }

    [Fact]
    public async Task An_agent_with_View_only_has_its_avatar_and_a_new_level_is_told_to_the_action_list()
    {
        using var rig = new Rig();
        Task Level(string access) => rig.Mock.PostAsync("/mock/agents", new[] { new { id = "a", name = "Ada", access, avatarVersion = "v1", status = "working" } });
        await Level("full");
        await rig.Engine.CheckAsync();
        var told = 0;
        rig.Engine.AgentsChanged += () => told++;
        await rig.CheckAsync(60);
        Assert.Equal((0, false), (told, rig.Engine.IsViewOnly("a")));
        await Level("view");
        await rig.CheckAsync(60);
        Assert.Equal((1, true), (told, rig.Engine.IsViewOnly("a")));
        Assert.Equal(("v1", AgentStatus.Working), (rig.Engine.View("a").Portrait!.Version, rig.Status("a")));
    }
}

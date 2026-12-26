namespace AgentKeys.Tests;

using AgentKeys.Core;

public class AvatarTests
{
    private static readonly string[] Eighty = Ids(80);

    [Fact]
    public void Queue_has_80_characters_without_a_repeat_and_neighbours_differ()
    {
        Assert.Equal(80, Character.Queue.Count);
        Assert.Equal(80, Character.Queue.Distinct().Count());
        Assert.All(Character.Queue.Zip(Character.Queue.Skip(1)), pair => Assert.True(pair.First.Shape != pair.Second.Shape && pair.First.Colour != pair.Second.Colour));
        Assert.All(Character.Queue, character => Assert.Equal(character, Character.Parse(character.ToString())));
        Assert.Null(Character.Parse("capsule-black"));
        Assert.Null(Character.Parse(null));
    }

    [Fact]
    public async Task Eighty_agents_get_different_characters_and_number_81_gets_initials()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(Named(Ids(82)));
        await rig.CheckAsync();
        Assert.Equal(Character.Queue, Eighty.Select(id => rig.Engine.CharacterOf(id).Character!));
        Assert.Null(rig.Engine.View("agent-081").Character);
        Assert.Null(rig.Engine.View("agent-082").Character);

        // Number 81 can still choose one.
        rig.Engine.Choose("agent-081", Character.Queue[5]);
        Assert.Equal(Character.Queue[5], rig.Engine.View("agent-081").Character);
        rig.Engine.Choose("agent-081", null);
        Assert.Null(rig.Engine.View("agent-081").Character);
    }

    [Fact]
    public async Task Agent_keeps_its_character_after_a_restart_a_new_order_and_a_new_name()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("a", "A"), ("b", "B"), ("c", "C"));
        await rig.CheckAsync();
        await rig.Mock.SetAgentsAsync(("new", "New"), ("c", "Other name"), ("a", "A"));

        using var next = rig.NewEngine();
        await next.CheckAsync();
        Assert.Equal(Character.Queue[0], next.CharacterOf("a").Character);
        Assert.Equal(Character.Queue[1], next.CharacterOf("b").Character); // no access now, but not forgotten
        Assert.Equal(Character.Queue[2], next.CharacterOf("c").Character);
        Assert.Equal(Character.Queue[3], next.CharacterOf("new").Character);
    }

    [Fact]
    public async Task File_from_version_0_2_gets_characters_in_its_order_and_keeps_them()
    {
        using var rig = new Rig();
        Directory.CreateDirectory(Path.GetDirectoryName(rig.AgentsFile)!);
        File.WriteAllText(rig.AgentsFile, """[{"Id":"b","Name":"Bee","Seen":"2029-12-31T12:00:00Z"},{"Id":"a","Name":"Ada","Seen":"2029-12-31T12:00:00Z"}]""");
        using (var engine = rig.NewEngine())
        {
            Assert.Equal(("Bee", Character.Queue[0]), (engine.View("b").Name, engine.View("b").Character));
            Assert.Equal(Character.Queue[1], engine.CharacterOf("a").Character);
        }

        await rig.Mock.SetAgentsAsync(("a", "Ada"), ("b", "Bee"));
        using var next = rig.NewEngine();
        await next.CheckAsync();
        Assert.Equal(Character.Queue[1], next.CharacterOf("a").Character);
        Assert.Equal(Character.Queue[0], next.CharacterOf("b").Character);
    }

    [Fact]
    public async Task Chosen_character_shows_at_once_stays_and_is_not_given_to_a_new_agent()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("a", "A"));
        rig.Engine.View("a");
        await rig.CheckAsync();
        var changed = new List<string>();
        rig.Engine.AgentChanged += changed.Add;
        rig.Engine.Choose("a", Character.Queue[1]);
        Assert.Equal(["a"], changed);
        Assert.Equal(Character.Queue[1], rig.Engine.View("a").Character);

        await rig.Mock.SetAgentsAsync(("a", "A"), ("b", "B"), ("c", "C"));
        using var next = rig.NewEngine();
        await next.CheckAsync();
        Assert.Equal((Character.Queue[1], true), next.CharacterOf("a"));
        Assert.Equal((Character.Queue[0], false), next.CharacterOf("b"));
        Assert.Equal((Character.Queue[2], false), next.CharacterOf("c"));
    }

    [Fact]
    public async Task Choice_that_another_agent_has_changes_only_one_agent()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("a", "A"), ("b", "B"));
        await rig.CheckAsync();
        rig.Engine.Choose("b", Character.Queue[0]);
        Assert.Equal((Character.Queue[0], false), rig.Engine.CharacterOf("a"));
        Assert.Equal((Character.Queue[0], true), rig.Engine.CharacterOf("b"));
        Assert.Equal("A", rig.Engine.OtherAgentWith(Character.Queue[0], "b"));

        rig.Engine.Choose("b", null);
        Assert.Equal((Character.Queue[1], false), rig.Engine.CharacterOf("b"));
        rig.Engine.Choose("a", null); // was automatic already
        Assert.Equal((Character.Queue[0], false), rig.Engine.CharacterOf("a"));
        rig.Engine.Choose("unknown", Character.Queue[3]);
        rig.Engine.Choose("a", new Character("star", "violet"));
        Assert.Equal(Character.Queue[0], rig.Engine.CharacterOf("a").Character);
    }

    [Fact]
    public async Task Long_break_does_not_change_avatars_but_a_deleted_agent_frees_its_own()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("gone", "Gone"), ("a", "A"));
        await rig.CheckAsync();
        await rig.Mock.SetAgentsAsync(("a", "A"), ("new", "New"));
        rig.Now += TimeSpan.FromDays(40);
        using var next = rig.NewEngine();
        Assert.Equal("Gone", next.View("gone").Name); // OpenBot has not answered yet
        await next.CheckAsync();
        Assert.Equal(Character.Queue[1], next.CharacterOf("a").Character);
        Assert.Equal(["a", "new"], next.Agents.Select(entry => entry.Agent.Id));
    }

    [Fact]
    public async Task Agent_seen_yesterday_is_not_forgotten_because_the_file_is_old()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("a", "A"), ("b", "B"));
        rig.Engine.View("a");
        await rig.CheckAsync();
        for (var day = 0; day < 40; day++)
        {
            await rig.CheckAsync(24 * 3600);
        }

        await rig.Mock.SetAgentsAsync(("b", "B"));
        rig.Now += TimeSpan.FromDays(1);
        using var next = rig.NewEngine();
        await next.CheckAsync();
        Assert.Equal(Character.Queue[0], next.CharacterOf("a").Character);
    }

    [Fact]
    public async Task Folder_goes_from_agent_to_shape_to_colour_and_back_to_the_agents()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("agent-1", "Ada"), ("agent-2", "Bee"));
        await rig.CheckAsync();
        var picker = new AvatarPicker(rig.Engine);
        Assert.Equal([AvatarPicker.Exit, "agent|agent-1", "agent|agent-2"], picker.Keys());

        picker.Press("agent|agent-2");
        var shapes = picker.Keys();
        Assert.Equal(["back|agent-2", "auto|agent-2", "shape|agent-2|capsule|green"], shapes.Take(3));
        Assert.Equal("back|agent-2", shapes[AvatarPicker.KeysOnPage]); // the first key of the second page
        Assert.Equal(Character.Shapes, shapes.Where(key => key.StartsWith("shape")).Select(key => key.Split('|')[2]));
        Assert.True(picker.Tile("auto|agent-2", Texts.English)!.Selected);

        picker.Press("shape|agent-2|capsule|green");
        var colours = picker.Keys();
        Assert.Equal(AvatarPicker.KeysOnPage, colours.Count); // all on one page
        Assert.Equal("Ada", picker.Tile("colour|agent-2|capsule|violet", Texts.English)!.Name); // who has it now
        picker.Press("back|agent-2|capsule");
        Assert.Equal(shapes, picker.Keys());

        picker.Press("shape|agent-2|capsule|green");
        picker.Press("colour|agent-2|capsule|red");
        Assert.Equal((new Character("capsule", "red"), true), rig.Engine.CharacterOf("agent-2"));
        Assert.Equal([AvatarPicker.Exit, "agent|agent-1", "agent|agent-2"], picker.Keys());

        picker.Press("agent|agent-2");
        Assert.True(picker.Tile("shape|agent-2|capsule|red", Texts.English)!.Selected);
        Assert.False(picker.Tile("auto|agent-2", Texts.English)!.Selected);
        Assert.Equal(Character.Queue[1], picker.Tile("auto|agent-2", Texts.English)!.Character);
        picker.Press("auto|agent-2");
        Assert.Equal((Character.Queue[1], false), rig.Engine.CharacterOf("agent-2"));

        picker.Press("agent|agent-1");
        picker.Press("back|agent-1");
        Assert.Equal(AvatarPicker.Exit, picker.Keys()[0]);
    }

    [Fact]
    public async Task Folder_with_0_and_30_agents()
    {
        using var rig = new Rig();
        var picker = new AvatarPicker(rig.Engine);
        await rig.CheckAsync();
        Assert.Equal([AvatarPicker.Exit, "none"], picker.Keys());
        picker.Press("none");
        Assert.Equal([null], rig.System.Opened);

        await rig.Mock.SetAgentsAsync(Named(Ids(30)));
        await rig.CheckAsync(31);
        var keys = picker.Keys();
        Assert.Equal(30, keys.Count(key => key != AvatarPicker.Exit));
        Assert.All(keys.Chunk(AvatarPicker.KeysOnPage), page => Assert.Equal(AvatarPicker.Exit, page[0]));
        Assert.All(keys.Where(key => key != AvatarPicker.Exit), key => Assert.NotNull(picker.Tile(key, Texts.Polish)));
        Assert.Null(picker.Tile("something else", Texts.Polish));
    }

    private static string[] Ids(int count) => Enumerable.Range(1, count).Select(i => $"agent-{i:000}").ToArray();

    private static (string, string)[] Named(string[] ids) => ids.Select(id => (id, id)).ToArray();
}

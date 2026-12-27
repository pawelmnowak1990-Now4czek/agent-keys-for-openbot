namespace AgentKeys.Tests;

using AgentKeys.Core;

public class HoldKeyTests
{
    private readonly List<string> _events = [];

    private HoldKey New(double limit = 5) => new(key => this.Add("chat " + key), key => this.Add("talk " + key), () => this.Add("beat"), () => this.Add("up"), TimeSpan.FromSeconds(limit));

    private void Add(string item)
    {
        lock (this._events)
        {
            this._events.Add(item);
        }
    }

    [Fact]
    public void Short_press_opens_the_chat_and_a_hold_talks()
    {
        using var key = this.New();
        key.Down("a");
        key.Up("a");
        key.Down("a");
        key.StillDown("a");
        key.StillDown("a");
        key.Up("a");
        key.Up("a");
        Assert.Equal(["chat a", "talk a", "beat", "beat", "up"], this._events);
    }

    [Fact]
    public async Task Lost_release_of_a_short_press_still_opens_the_chat_once()
    {
        using var key = this.New(0.05);
        key.Down("a");
        await Task.Delay(400);
        key.Up("a");
        Assert.Equal(["chat a"], this._events);
    }

    [Fact]
    public void Events_of_another_key_change_nothing()
    {
        using var key = this.New();
        key.Down("a");
        key.StillDown("b");
        key.Up("b");
        Assert.Empty(this._events);
        key.Down("c");
        key.Up("a");
        key.Up("c");
        Assert.Equal(["chat c"], this._events);
    }
}

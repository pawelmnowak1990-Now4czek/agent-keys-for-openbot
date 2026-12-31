namespace AgentKeys.Tests;

using System.Diagnostics;
using System.Net.Sockets;

using AgentKeys.Core;

public sealed class VoiceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("akv-").FullName;
    private readonly List<string> _log = [];
    private DateTime _now = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private Socket? _helper;
    private StreamReader? _lines;

    public void Dispose()
    {
        this._helper?.Dispose();
        Directory.Delete(this._folder, true);
    }

    private readonly List<(string Agent, string Text)> _sent = [];
    private SendOutcome _outcome = SendOutcome.Sent;

    /// <summary>What the keypad shows: it asks for a picture after each change, but only of the page that it shows.</summary>
    private string? _onKeypad = string.Empty;

    private Voice New(Action<string>? start = null)
    {
        var voice = new Voice(start ?? this.Connect, this._folder, (agent, text) =>
        {
            this._sent.Add((agent, text));
            return Task.FromResult(this._outcome);
        }, this._log.Add, () => this._now);
        voice.Changed += () =>
        {
            if (this._onKeypad is { } place)
            {
                voice.Shown(place);
            }
        };
        return voice;
    }

    /// <summary>Stands in for the helper.</summary>
    private void Connect(string path)
    {
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        this._helper = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        this._helper.Connect(new UnixDomainSocketEndPoint(path));
        this._lines = new StreamReader(new NetworkStream(this._helper));
    }

    /// <summary>A line of the helper about this recording.</summary>
    private void Say(int id, string name, string value) => this.Say(System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { [name] = value, ["id"] = $"{id}" }));

    private void Say(string json) => this._helper!.Send(System.Text.Encoding.UTF8.GetBytes(json + "\n"));

    private static async Task<VoiceView> Until(Voice voice, VoiceState state, int seconds = 5)
    {
        for (var end = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < end; await Task.Delay(10))
        {
            if (voice.View.State == state)
            {
                return voice.View;
            }
        }

        throw new Xunit.Sdk.XunitException($"State {voice.View.State} ({voice.View.Problem}), not {state}");
    }

    private async Task<string?> Line() => await this._lines!.ReadLineAsync(new CancellationTokenSource(5000).Token);

    private async Task Connected()
    {
        for (var i = 0; this._lines is null && i < 500; i++)
        {
            await Task.Delay(10);
        }
    }

    /// <summary>Holds the key for this time, with a helper that hears something.</summary>
    private async Task Speak(Voice voice, string agent, int id, double seconds = 2)
    {
        voice.Press(agent, "pl-PL");
        await this.Connected();
        if (id == 1)
        {
            this.Say("""{"state":"ready"}""");
        }

        Assert.Equal($"start {id} pl-PL", await this.Line());
        this.Say(id, "state", "listening");
        await Until(voice, VoiceState.Listening);
        this._now += TimeSpan.FromSeconds(seconds);
        voice.Release();
    }

    [Fact]
    public async Task Hold_talk_and_release_sends_the_text_after_3_seconds()
    {
        using var voice = this.New();
        Assert.False(voice.IsOn);
        await this.Speak(voice, "a", 1);
        Assert.Equal("stop", await this.Line());
        this.Say(1, "state", "working");
        this.Say(1, "text", "Zr\u00f3b to\u202E teraz\nok");
        var view = await Until(voice, VoiceState.Text);
        Assert.Equal(("Zr\u00f3b to teraz ok", TimeSpan.FromSeconds(2), 3), (view.Text, view.Held, view.Seconds));
        this._now += TimeSpan.FromSeconds(2.9);
        voice.Tick();
        Assert.Equal((VoiceState.Text, 1), (voice.View.State, voice.View.Seconds));
        Assert.Empty(this._sent);
        this._now += TimeSpan.FromSeconds(0.2);
        voice.Tick();
        voice.Tick();
        await Until(voice, VoiceState.Sent);
        Assert.Equal([("a", "Zr\u00f3b to teraz ok")], this._sent);
        Assert.DoesNotContain(this._log, line => line.Contains("teraz"));
        this._now += TimeSpan.FromSeconds(4);
        voice.Tick();
        Assert.Equal(VoiceState.Off, voice.View.State);
        Assert.Equal(["voice.on"], Directory.GetFiles(this._folder).Select(Path.GetFileName));
        using var next = this.New();
        Assert.True(next.IsOn);
    }

    [Fact]
    public async Task Clear_stops_the_message()
    {
        using var voice = this.New();
        await this.Speak(voice, "a", 1);
        this.Say(1, "text", "nie to");
        await Until(voice, VoiceState.Text);
        voice.Clear();
        this._now += TimeSpan.FromSeconds(10);
        voice.Tick();
        await Task.Delay(100);
        Assert.Equal(VoiceState.Off, voice.View.State);
        Assert.Empty(this._sent);
    }

    [Fact]
    public async Task Late_text_does_not_go_to_the_next_agent()
    {
        using var voice = this.New();
        await this.Speak(voice, "a", 1);
        Assert.Equal("stop", await this.Line());
        voice.Clear();
        Assert.Equal("cancel", await this.Line());
        await this.Speak(voice, "b", 3);
        this.Say(1, "text", "do pierwszego");
        await Task.Delay(100);
        Assert.Equal((VoiceState.Working, "b"), (voice.View.State, voice.View.AgentId));
        this.Say(3, "text", "do drugiego");
        await Until(voice, VoiceState.Text);
        this._now += TimeSpan.FromSeconds(4);
        voice.Tick();
        await Until(voice, VoiceState.Sent);
        Assert.Equal([("b", "do drugiego")], this._sent);
    }

    [Fact]
    public async Task Tap_is_not_a_recording_and_does_not_block_the_next_one()
    {
        using var voice = this.New();
        voice.Press("a", "pl-PL");
        await this.Connected();
        this.Say("""{"state":"ready"}""");
        Assert.Equal("start 1 pl-PL", await this.Line());
        this._now += TimeSpan.FromSeconds(0.1);
        voice.Release();
        Assert.Equal((VoiceState.Problem, "early"), (voice.View.State, voice.View.Problem));
        Assert.Equal("cancel", await this.Line());
        await this.Speak(voice, "a", 2);
        Assert.Equal(VoiceState.Working, voice.View.State);
    }

    [Fact]
    public async Task Lost_release_is_noticed_when_the_repeats_stop()
    {
        using var voice = this.New();
        voice.Press("a", "pl-PL", watched: true);
        await this.Connected();
        this.Say("""{"state":"ready"}""");
        await this.Line();
        this.Say(1, "state", "listening");
        await Until(voice, VoiceState.Listening);
        this._now += TimeSpan.FromSeconds(0.5);
        voice.Beat();
        for (var i = 0; i < 90; i++)
        {
            this._now += TimeSpan.FromSeconds(0.033);
            voice.Beat();
            voice.Tick();
        }

        Assert.Equal(VoiceState.Listening, voice.View.State);
        this._now += TimeSpan.FromSeconds(0.5);
        voice.Tick();
        Assert.Equal(VoiceState.Working, voice.View.State);
        Assert.Equal(3.47, voice.View.Held.TotalSeconds, 1);
        Assert.Equal("stop", await this.Line());
        voice.Release();
        Assert.Equal(VoiceState.Working, voice.View.State);
    }

    [Fact]
    public async Task Helper_that_hangs_gives_a_problem_and_the_next_press_a_new_helper()
    {
        using var voice = this.New();
        await this.Speak(voice, "a", 1);
        this._now += TimeSpan.FromSeconds(30);
        voice.Tick();
        Assert.Equal(VoiceState.Working, voice.View.State);
        this._now += TimeSpan.FromSeconds(16);
        voice.Tick();
        Assert.Equal((VoiceState.Problem, "speech"), (voice.View.State, voice.View.Problem));
        this._lines = null;
        voice.Press("a", "pl-PL");
        await this.Connected();
        this.Say("""{"state":"ready"}""");
        Assert.Equal("start 2 pl-PL", await this.Line());
    }

    [Fact]
    public async Task Speech_model_comes_once_and_its_percent_shows()
    {
        using var voice = this.New();
        voice.Press("a", "pl-PL");
        await this.Connected();
        this.Say("""{"state":"ready"}""");
        Assert.Equal("start 1 pl-PL", await this.Line());
        this.Say("""{"state":"downloading","percent":"0","id":"1"}""");
        await Until(voice, VoiceState.Downloading);
        voice.Release();
        this.Say("""{"state":"downloading","percent":"34","id":"1"}""");
        for (var i = 0; i < 500 && voice.View.Percent != 34; i++)
        {
            await Task.Delay(10);
        }

        Assert.Equal("Pobieram 34%", Texts.For("pl").OnKey(voice.View));

        // A slow network is not a helper that hangs. And the user may leave the page and come back meanwhile.
        this._now += TimeSpan.FromMinutes(5);
        voice.Tick();
        Assert.Equal(VoiceState.Downloading, voice.View.State);
        voice.Clear();
        voice.Press("b", "pl-PL");
        Assert.Equal("start 3 pl-PL", await this.Line());
        this.Say("""{"state":"downloading","percent":"60","id":"3"}""");
        Assert.Equal(60, (await Until(voice, VoiceState.Downloading)).Percent);
        voice.Release();
        this.Say("""{"state":"ready","id":"3"}""");
        await Until(voice, VoiceState.Off);
        voice.Press("b", "pl-PL");
        Assert.Equal("start 4 pl-PL", await this.Line());
        Assert.Empty(this._sent);
    }

    [Theory]
    [InlineData(SendOutcome.NotAllowed, "access")]
    [InlineData(SendOutcome.Limit, "limit")]
    [InlineData(SendOutcome.Unclear, "send")]
    public async Task Message_that_does_not_arrive_is_not_called_sent(SendOutcome outcome, string problem)
    {
        this._outcome = outcome;
        using var voice = this.New();
        await this.Speak(voice, "a", 1);
        this.Say(1, "text", "halo");
        await Until(voice, VoiceState.Text);
        this._now += TimeSpan.FromSeconds(4);
        voice.Tick();
        Assert.Equal(problem, (await Until(voice, VoiceState.Problem)).Problem);
        Assert.Single(this._sent);

        // The user can read it. Then the key shows the agent again, without a press.
        this._now += TimeSpan.FromSeconds(7);
        voice.Tick();
        Assert.Equal(VoiceState.Problem, voice.View.State);
        this._now += TimeSpan.FromSeconds(2);
        voice.Tick();
        Assert.Equal(VoiceState.Off, voice.View.State);
        Assert.Single(this._sent);
    }

    [Fact]
    public async Task Agent_that_programs_may_only_see_has_its_state_but_no_microphone_and_no_questions()
    {
        using var rig = new Rig();
        await rig.Mock.PostAsync("/mock/agents", new object[] { new { id = "a", name = "Ada", access = "view", status = "needs-person" }, new { id = "b", name = "Bo", access = "full" } });
        await rig.CheckAsync(0);
        Assert.Equal((true, false), (rig.Engine.IsViewOnly("a"), rig.Engine.IsViewOnly("b")));
        Assert.Equal(AgentStatus.NeedsPerson, rig.Status("a"));

        using var voice = this.New();
        var page = new AgentPage(rig.Engine, () => rig.Now, () => "a", voice);
        await page.RefreshAsync();
        Assert.Equal(["state", "chat", "time", "queue", "view", "empty", "empty", "empty"], page.Keys().Select(key => key.Split('|')[0]));
        Assert.All(new[] { Texts.English, Texts.Polish }, texts => Assert.InRange(page.Tile("view|a", texts)!.Lines!.Count, 1, TextSize.Large.LinesOnKey));
        page.Talk("talk|a", true, Texts.English);
        page.Talk("talk|a", false, Texts.English);
        Assert.Equal(VoiceState.Off, voice.View.State);
        Assert.All(await rig.Mock.RequestsAsync(), request => Assert.Equal("/v1/agents", request.GetProperty("path").GetString()));

        // The user gives the full access: the microphone comes, without a restart.
        await rig.Mock.PostAsync("/mock/agents", new object[] { new { id = "a", name = "Ada", access = "full" } });
        await rig.CheckAsync();
        Assert.Contains("talk|a", page.Keys());
    }

    [Fact]
    public async Task Message_goes_to_OpenBot_once_with_a_key()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("a", "Ada"));
        Assert.Equal(SendOutcome.Sent, await rig.Engine.SendMessageAsync("a", "Cześć \"Ada\""));
        var request = (await rig.Mock.RequestsAsync()).Single();
        Assert.Equal("/v1/agents/a/messages", request.GetProperty("path").GetString());
        var body = System.Text.Json.JsonDocument.Parse(request.GetProperty("body").GetString()!).RootElement;
        Assert.Equal("Cześć \"Ada\"", body.GetProperty("text").GetString());
        Assert.StartsWith("agent-keys-", body.GetProperty("clientMessageId").GetString());

        // No clear answer: one more try with the same key, so OpenBot takes it only once.
        await rig.Mock.PostAsync("/mock/fail", new { status = 500 });
        Assert.Equal(SendOutcome.Unclear, await rig.Engine.SendMessageAsync("a", "x"));
        var keys = (await rig.Mock.RequestsAsync()).Skip(1).Select(item => System.Text.Json.JsonDocument.Parse(item.GetProperty("body").GetString()!).RootElement.GetProperty("clientMessageId").GetString()).ToArray();
        Assert.Equal(2, keys.Length);
        Assert.Single(keys.Distinct());
        Assert.Equal(SendOutcome.Unclear, await rig.Engine.SendMessageAsync("..", "x"));
        Assert.DoesNotContain(rig.Log, line => line.Contains("Ada") || line.Contains("Cze"));
    }

    [Fact]
    public async Task First_time_macOS_asks_and_the_page_is_free_again()
    {
        using var voice = this.New();
        voice.Press("a", "pl-PL");
        await this.Connected();
        this.Say("""{"state":"ready"}""");
        await this.Line();
        this.Say(1, "state", "asking");
        await Until(voice, VoiceState.Asking);
        this._now += TimeSpan.FromSeconds(2);
        voice.Release();
        this._now += TimeSpan.FromSeconds(60);
        voice.Tick();
        this.Say(1, "state", "ready");
        await Until(voice, VoiceState.Off);
        voice.Press("a", "pl-PL");
        Assert.Equal("start 2 pl-PL", await this.Line());
        this.Say(2, "problem", "microphone");
        Assert.Equal("microphone", (await Until(voice, VoiceState.Problem)).Problem);
    }

    [Fact]
    public async Task Helper_that_stops_or_does_not_start_is_a_problem_and_not_a_hang()
    {
        using var broken = this.New(_ => throw new System.ComponentModel.Win32Exception());
        broken.Press("a", "pl-PL");
        Assert.Equal("helper", (await Until(broken, VoiceState.Problem)).Problem);

        using var voice = this.New();
        voice.Press("a", "pl-PL");
        await this.Connected();
        this.Say("""{"state":"ready"}""");
        await this.Line();
        this._helper!.Dispose();
        Assert.Equal("helper", (await Until(voice, VoiceState.Problem)).Problem);

        using var old = new Voice(_ => throw new InvalidOperationException(), this._folder, supported: false);
        old.Press("a", "pl-PL");
        Assert.Equal("system", old.View.Problem);
    }

    [Theory]
    [InlineData(null, "silence", "late")]
    [InlineData(0.1, "silence", "late")]
    [InlineData(1.5, "silence", "silence")]
    [InlineData(null, "speech", "no-start")]
    [InlineData(1.5, "speech", "speech")]
    public async Task Slow_microphone_is_not_the_same_as_silence(double? heard, string problem, string expected)
    {
        using var voice = this.New();
        voice.Press("a", "pl-PL");
        await this.Connected();
        this.Say("""{"state":"ready"}""");
        Assert.Equal("start 1 pl-PL", await this.Line());
        this._now += TimeSpan.FromSeconds(3);
        if (heard is { } seconds)
        {
            this.Say(1, "state", "listening");
            await Until(voice, VoiceState.Listening);
            this._now += TimeSpan.FromSeconds(seconds);
        }

        voice.Release();
        Assert.Equal("stop", await this.Line());
        if (heard is null)
        {
            // The microphone starts only now, as AirPods do.
            this.Say(1, "state", "listening");
        }

        this.Say(1, "problem", problem);
        Assert.Equal(expected, (await Until(voice, VoiceState.Problem)).Problem);
    }

    /// <summary>The words "halo" wait on a page, and it is this long since they show.</summary>
    private async Task<Voice> Waiting(double seconds)
    {
        var voice = this.New();
        await this.Speak(voice, "a", 1);
        Assert.Equal("stop", await this.Line());
        this.Say(1, "text", "halo");
        await Until(voice, VoiceState.Text);
        this._now += TimeSpan.FromSeconds(seconds);
        voice.Tick();
        return voice;
    }

    private static void Down(Voice voice, bool watched = true, string agent = "a") => voice.Press(agent, "pl-PL", watched, tapSends: true);

    [Fact]
    public async Task Short_press_sends_the_waiting_words_at_once_and_only_once()
    {
        using var voice = await this.Waiting(1);
        Assert.Equal((true, "Wyślij", "Send now"), (voice.View.CanSend, Texts.Polish.OnKey(voice.View), Texts.English.OnKey(voice.View)));
        Down(voice);
        this._now += TimeSpan.FromSeconds(0.1);
        Assert.Empty(this._sent);
        voice.Release();
        Down(voice);
        voice.Release();
        await Until(voice, VoiceState.Sent);
        this._now += TimeSpan.FromSeconds(3);
        voice.Tick();
        await Task.Delay(50);
        Assert.Equal(("a", "halo"), Assert.Single(this._sent));
        Assert.Equal("Mów", Texts.Polish.OnKey(voice.View));
    }

    [Fact]
    public async Task Hold_records_again_and_the_old_words_never_go_also_when_their_time_ends_meanwhile()
    {
        using var voice = await this.Waiting(2.8);
        Down(voice);
        this._now += TimeSpan.FromSeconds(0.5);
        voice.Tick();
        Assert.Equal(VoiceState.Text, voice.View.State);
        voice.Beat();
        Assert.Equal("start 2 pl-PL", await this.Line());
        this.Say(2, "state", "listening");
        await Until(voice, VoiceState.Listening);
        this._now += TimeSpan.FromSeconds(1);
        voice.Beat();
        voice.Release();
        Assert.Equal("stop", await this.Line());
        this.Say(2, "text", "nowe");
        await Until(voice, VoiceState.Text);
        this._now += TimeSpan.FromSeconds(3.1);
        voice.Tick();
        await Until(voice, VoiceState.Sent);
        Assert.Equal(("a", "nowe"), Assert.Single(this._sent));
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.7)]
    public async Task Press_that_comes_too_early_does_not_send_and_the_3_seconds_go_on(double seconds)
    {
        using var voice = await this.Waiting(seconds);
        Assert.Equal((false, "Mów"), (voice.View.CanSend, Texts.Polish.OnKey(voice.View)));
        Down(voice);
        this._now += TimeSpan.FromSeconds(0.1);
        voice.Release();
        await Task.Delay(50);
        Assert.Empty(this._sent);
        Assert.Equal(VoiceState.Text, voice.View.State);
        this._now += TimeSpan.FromSeconds(3);
        voice.Tick();
        await Until(voice, VoiceState.Sent);
        Assert.Single(this._sent);
    }

    [Fact]
    public async Task Press_that_began_before_the_words_does_not_send()
    {
        using var voice = this.New();
        await this.Speak(voice, "a", 1);
        Down(voice);
        this.Say(1, "text", "halo");
        await Until(voice, VoiceState.Text);
        this._now += TimeSpan.FromSeconds(1);
        voice.Tick();
        voice.Release();
        await Task.Delay(50);
        Assert.Equal((VoiceState.Text, 0), (voice.View.State, this._sent.Count));
    }

    [Fact]
    public async Task Lost_release_of_a_short_press_sends_a_moment_later()
    {
        using var voice = await this.Waiting(1);
        Down(voice);
        this._now += TimeSpan.FromSeconds(1);
        voice.Tick();
        await Until(voice, VoiceState.Sent);
        Assert.Single(this._sent);
    }

    [Fact]
    public async Task Keypad_with_presses_only_sends_at_the_press()
    {
        using var voice = await this.Waiting(1);
        Down(voice, watched: false);
        await Until(voice, VoiceState.Sent);
        Assert.Single(this._sent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Clear_wins_over_a_press_that_is_not_sent_yet(bool released)
    {
        using var voice = await this.Waiting(1);
        this._onKeypad = null;
        Down(voice);
        if (released)
        {
            voice.Release();
        }

        voice.Clear();
        this._onKeypad = string.Empty;
        voice.Shown(string.Empty);
        voice.Beat();
        voice.Release();
        this._now += TimeSpan.FromSeconds(4);
        voice.Tick();
        await Task.Delay(50);
        Assert.Equal(VoiceState.Off, voice.View.State);
        Assert.Empty(this._sent);
    }

    [Fact]
    public async Task Press_sends_nothing_when_the_keypad_does_not_show_the_words_any_more()
    {
        using var voice = await this.Waiting(1);
        this._onKeypad = "another page";
        Down(voice);
        voice.Release();
        this._now += TimeSpan.FromSeconds(1.1);
        voice.Tick();
        voice.Shown(string.Empty);
        await Task.Delay(50);
        Assert.Equal(VoiceState.Off, voice.View.State);
        Assert.Empty(this._sent);
    }

    [Fact]
    public async Task Press_and_the_end_of_the_3_seconds_together_send_once()
    {
        using var voice = await this.Waiting(2.95);
        Down(voice);
        this._now += TimeSpan.FromSeconds(0.1);
        voice.Tick();
        Parallel.Invoke(voice.Release, voice.Tick, () => voice.Shown(string.Empty), voice.Tick, voice.Release);
        await Until(voice, VoiceState.Sent);
        await Task.Delay(50);
        Assert.Single(this._sent);
    }

    [Theory]
    [InlineData("microphone")]
    [InlineData("no-microphone")]
    [InlineData("late")]
    [InlineData("no-start")]
    [InlineData("download")]
    [InlineData("silence")]
    [InlineData("mute")]
    [InlineData("early")]
    [InlineData("access")]
    [InlineData("limit")]
    [InlineData("send")]
    [InlineData("system")]
    [InlineData("speech")]
    public void Each_problem_fits_on_one_key_in_both_languages(string problem)
    {
        var (english, polish) = (Texts.English.VoiceProblem(problem), Texts.Polish.VoiceProblem(problem));
        Assert.NotEqual(english, polish);
        Assert.All([english, polish], text => Assert.Contains(TextSize.All, letters => KeyText.Wrap(text, letters.LineWidth).Count <= letters.LinesOnChoice));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("another page")]
    public async Task Words_that_the_keypad_does_not_show_any_more_do_not_go(string? shown)
    {
        using var voice = this.New();
        await this.Speak(voice, "a", 1);
        this.Say(1, "text", "halo");
        await Until(voice, VoiceState.Text);

        // The user left the page, and the service said nothing about it.
        this._onKeypad = shown;
        for (var i = 0; i < 50; i++)
        {
            this._now += TimeSpan.FromSeconds(0.1);
            voice.Tick();
        }

        await Task.Delay(50);
        Assert.Equal(VoiceState.Off, voice.View.State);
        Assert.Empty(this._sent);
        Assert.Contains(this._log, line => line.Contains("not sent"));

        // A page that opens later does not bring them back.
        voice.Shown(string.Empty);
        await Task.Delay(50);
        Assert.Empty(this._sent);
    }

    [Theory]
    [InlineData("back|a", true)]
    [InlineData("back|a", false)]
    [InlineData("agent|b", true)]
    [InlineData("agent|b", false)]
    public async Task Leaving_the_page_stops_words_that_did_not_go_yet(string key, bool shown)
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("a", "Ada"), ("b", "Bo"));
        await rig.CheckAsync(0);
        using var voice = this.New();
        var page = new AgentPage(rig.Engine, () => rig.Now, null, voice);
        await page.PressAsync("agent|a");
        await this.Speak(voice, "a", 1);
        if (shown)
        {
            this.Say(1, "text", "halo");
            await Until(voice, VoiceState.Text);
        }

        await page.PressAsync(key);
        Assert.Equal(VoiceState.Off, voice.View.State);

        // Also words that the helper finds only now go nowhere.
        this.Say(1, "text", "halo");
        await Task.Delay(100);
        this._now += TimeSpan.FromSeconds(10);
        voice.Tick();
        await Task.Delay(50);
        Assert.Equal(VoiceState.Off, voice.View.State);
        Assert.Empty(this._sent);
    }

    [Theory]
    [InlineData("-91", "mute")]
    [InlineData("-120", "mute")]
    [InlineData("-48", "silence")]
    [InlineData("loud", "silence")]
    [InlineData(null, "silence")]
    public async Task Microphone_that_gives_nothing_is_not_called_silence_and_the_log_has_no_words(string? loudest, string expected)
    {
        using var voice = this.New();
        await this.Speak(voice, "a", 1);
        this.Say(System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string?> { ["problem"] = "silence", ["loudest"] = loudest, ["microphone"] = "Paweł’s iPhone", ["id"] = "1" }));
        Assert.Equal(expected, (await Until(voice, VoiceState.Problem)).Problem);
        Assert.Equal("stop", await this.Line());

        await this.Speak(voice, "a", 2);
        this.Say(System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { ["text"] = "secret words", ["loudest"] = "-12", ["microphone"] = "bluetooth", ["id"] = "2" }));
        await Until(voice, VoiceState.Text);
        Assert.Contains("Voice: text, loudest -12 dB, bluetooth.", this._log);
        Assert.DoesNotContain(this._log, line => line.Contains("secret") || line.Contains("Paweł"));
    }

    [Fact]
    public async Task Page_has_the_microphone_in_its_corner_and_shows_what_it_heard()
    {
        using var rig = new Rig();
        await rig.Mock.SetAgentsAsync(("a", "Ada"), ("b", "Bo"));
        await rig.CheckAsync(0);
        using var voice = this.New();
        var page = new AgentPage(rig.Engine, () => rig.Now, () => "a", voice);
        Assert.Equal(("talk|a", 8), (page.Keys()[7], page.Keys().Count));
        Assert.DoesNotContain(new AgentPage(rig.Engine, () => rig.Now, () => "a").Keys(), key => key.StartsWith("talk"));

        page.Talk("talk|a", true, Texts.Polish);
        await this.Connected();
        this.Say("""{"state":"ready"}""");
        Assert.Equal("start 1 pl-PL", await this.Line());
        this.Say(1, "state", "listening");
        await Until(voice, VoiceState.Listening);
        Assert.Equal(("Słucham", true), (page.Tile("talk|a", Texts.Polish)!.Label, page.Tile("talk|a", Texts.Polish)!.Active));
        Assert.Equal("Mów", page.Tile("talk|b", Texts.Polish)!.Label);
        this._now += TimeSpan.FromSeconds(4);
        page.Talk("talk|a", false, Texts.Polish);
        this.Say(1, "text", "Sprawdź proszę, czy na stronie działa formularz, i daj mi znać, co trzeba poprawić.");
        await Until(voice, VoiceState.Text);
        Assert.Equal(["state", "chat", "said", "said", "said", "clear", "sends", "talk"], page.Keys().Select(key => key.Split('|')[0]));
        Assert.Equal("Sprawdź proszę, czy na stronie działa formularz, i daj mi znać, co trzeba poprawić.", string.Join(' ', page.Keys().Where(key => key.StartsWith("said")).SelectMany(key => page.Tile(key, Texts.Polish)!.Lines!).Select(line => line.Text)));
        Assert.Equal(PageTileKind.Talk, page.Tile("talk|a", Texts.Polish)!.Kind);
        this._now += TimeSpan.FromSeconds(1);
        voice.Tick();
        Assert.Equal((PageTileKind.SendNow, "Wyślij"), (page.Tile("talk|a", Texts.Polish)!.Kind, page.Tile("talk|a", Texts.Polish)!.Label));
        await page.PressAsync("clear|a");
        Assert.DoesNotContain(page.Keys(), key => key.StartsWith("said"));

        // Cleared in time: nothing went to the agent.
        this._now += TimeSpan.FromSeconds(10);
        voice.Tick();
        Assert.Empty(this._sent);
        Assert.All(await rig.Mock.RequestsAsync(), request => Assert.Equal("GET", request.GetProperty("method").GetString()));
    }

    /// <summary>The real helper, built with "tools/build-voice.sh folder test", with a sound file for a microphone.</summary>
    [Fact]
    public async Task Real_helper_turns_speech_into_text()
    {
        // VOICE_HELPER: tools/build-voice.sh <folder> test. VOICE_MODEL: a folder where that helper already put the speech model.
        if (Environment.GetEnvironmentVariable("VOICE_HELPER") is not { Length: > 0 } helper)
        {
            return;
        }

        var sound = Path.Combine(this._folder, "speech.aiff");
        Process.Start("/usr/bin/say", ["-v", "Zosia", "-o", sound, "Sprawdź proszę pull request, czy na stronie działa formularz."])!.WaitForExit();
        var silent = sound + ".silent";
        var programs = new List<Process>();
        using var voice = this.New(socket => programs.Add(Process.Start(new ProcessStartInfo(helper, ["--socket", socket]) { Environment = { ["VOICE_FILE"] = sound } })!));
        for (var i = 0; i < 2; i++)
        {
            voice.Press("a", "pl-PL");
            await Until(voice, VoiceState.Listening, 15);
            this._now += TimeSpan.FromSeconds(2);
            voice.Release();
            Assert.Contains("formularz", (await Until(voice, VoiceState.Text, 40)).Text);
        }

        // A tap, and then a recording without any sound: both end, and the helper still works after them.
        voice.Press("a", "pl-PL");
        voice.Release();
        Assert.Equal("early", voice.View.Problem);
        File.WriteAllText(silent, string.Empty);
        voice.Press("a", "pl-PL");
        await Until(voice, VoiceState.Listening, 15);
        this._now += TimeSpan.FromSeconds(2);
        voice.Release();
        Assert.Equal("mute", (await Until(voice, VoiceState.Problem, 5)).Problem);
        Assert.Contains(this._log, line => line.StartsWith("Voice: silence, loudest -120 dB"));
        Assert.Contains(this._log, line => System.Text.RegularExpressions.Regex.IsMatch(line, "^Voice: text, loudest -?[0-9]{1,2} dB"));
        File.Delete(silent);
        voice.Press("a", "pl-PL");
        await Until(voice, VoiceState.Listening, 15);
        this._now += TimeSpan.FromSeconds(2);
        voice.Release();
        await Until(voice, VoiceState.Text, 15);

        var program = Assert.Single(programs);
        voice.Dispose();
        Assert.True(program.WaitForExit(3000), "the helper ends with the plugin");
    }

    [Fact]
    public void A_helper_that_macOS_protects_does_not_stop_the_keys()
    {
        // After the first start of the helper, macOS refuses every change to it. "uchg" gives the same refusal.
        var file = Path.GetTempFileName();
        static void Flags(string flag, string path) => System.Diagnostics.Process.Start("/usr/bin/chflags", [flag, path]).WaitForExit();
        try
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Assert.True(Voice.CanRun(file));
            Assert.True(File.GetUnixFileMode(file).HasFlag(UnixFileMode.UserExecute));
            Flags("uchg", file);
            Assert.Throws<UnauthorizedAccessException>(() => File.SetUnixFileMode(file, File.GetUnixFileMode(file)));
            Assert.True(Voice.CanRun(file));

            Flags("nouchg", file);
            File.SetUnixFileMode(file, UnixFileMode.UserRead);
            Flags("uchg", file);
            Assert.False(Voice.CanRun(file));
            Assert.False(Voice.CanRun(file + ".missing"));
        }
        finally
        {
            Flags("nouchg", file);
            File.Delete(file);
        }
    }
}

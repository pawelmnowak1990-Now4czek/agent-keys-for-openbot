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

    private Voice New(Action<string>? start = null) => new(start ?? this.Connect, this._folder, this._log.Add, () => this._now);

    /// <summary>Stands in for the helper.</summary>
    private void Connect(string path)
    {
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        this._helper = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        this._helper.Connect(new UnixDomainSocketEndPoint(path));
        this._lines = new StreamReader(new NetworkStream(this._helper));
    }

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

    [Fact]
    public async Task Hold_talk_and_release_gives_the_text()
    {
        using var voice = this.New();
        voice.Press("a", "pl-PL");
        Assert.Equal((VoiceState.Starting, "a"), (voice.View.State, voice.View.AgentId));
        await this.Connected();
        this.Say("""{"state":"ready"}""");
        Assert.Equal("start pl-PL", await this.Line());
        this.Say("""{"state":"listening"}""");
        await Until(voice, VoiceState.Listening);
        this._now += TimeSpan.FromSeconds(2.5);
        voice.Release();
        Assert.Equal("stop", await this.Line());
        this.Say("""{"state":"working"}""");
        this.Say("{\"text\":\"Zr\u00f3b to\\u202E teraz\\nok\"}");
        var view = await Until(voice, VoiceState.Text);
        Assert.Equal(("Zr\u00f3b to teraz ok", TimeSpan.FromSeconds(2.5)), (view.Text, view.Held));
        Assert.DoesNotContain(this._log, line => line.Contains("teraz"));

        // The next time the helper is there already.
        voice.Press("b", "en-US");
        Assert.Equal("start en-US", await this.Line());
        Assert.Equal(string.Empty, voice.View.Text);
        voice.Clear();
        Assert.Equal("cancel", await this.Line());
        this.Say("""{"text":"too late"}""");
        await Task.Delay(100);
        Assert.Equal(VoiceState.Off, voice.View.State);
        Assert.Empty(Directory.GetFiles(this._folder));
    }

    [Fact]
    public async Task Without_a_release_the_second_press_ends_it()
    {
        using var voice = this.New();
        voice.Press("a", "pl-PL");
        await this.Connected();
        this.Say("""{"state":"ready"}""");
        await this.Line();
        this.Say("""{"state":"listening"}""");
        await Until(voice, VoiceState.Listening);
        voice.Press("a", "pl-PL");
        Assert.Equal("stop", await this.Line());
        Assert.Equal(VoiceState.Working, voice.View.State);
    }

    [Fact]
    public async Task First_time_macOS_asks_and_the_page_is_free_again()
    {
        using var voice = this.New();
        voice.Press("a", "pl-PL");
        await this.Connected();
        this.Say("""{"state":"ready"}""");
        await this.Line();
        this.Say("""{"state":"asking"}""");
        await Until(voice, VoiceState.Asking);
        voice.Release();
        this.Say("""{"state":"ready"}""");
        await Until(voice, VoiceState.Off);
        voice.Press("a", "pl-PL");
        Assert.Equal("stop", await this.Line());
        Assert.Equal("start pl-PL", await this.Line());
        this.Say("""{"problem":"microphone"}""");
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
        Assert.Equal("start pl-PL", await this.Line());
        this.Say("""{"state":"listening"}""");
        await Until(voice, VoiceState.Listening);
        Assert.Equal(("Słucham", true), (page.Tile("talk|a", Texts.Polish)!.Label, page.Tile("talk|a", Texts.Polish)!.Active));
        Assert.Equal("Mów", page.Tile("talk|b", Texts.Polish)!.Label);
        page.Talk("talk|a", false, Texts.Polish);
        this.Say("""{"text":"Sprawdź proszę, czy na stronie działa formularz, i daj mi znać, co trzeba poprawić."}""");
        await Until(voice, VoiceState.Text);
        Assert.Equal(["state", "chat", "said", "said", "said", "clear", "held", "talk"], page.Keys().Select(key => key.Split('|')[0]));
        Assert.Equal("Sprawdź proszę, czy na stronie działa formularz, i daj mi znać, co trzeba poprawić.", string.Join(' ', page.Keys().Where(key => key.StartsWith("said")).SelectMany(key => page.Tile(key, Texts.Polish)!.Lines!).Select(line => line.Text)));
        await page.PressAsync("clear|a");
        Assert.DoesNotContain(page.Keys(), key => key.StartsWith("said"));

        // TRIAL: nothing of this goes to an agent.
        Assert.All(await rig.Mock.RequestsAsync(), request => Assert.Equal("GET", request.GetProperty("method").GetString()));
    }

    /// <summary>The real helper, built with "tools/build-voice.sh folder test", with a sound file for a microphone.</summary>
    [Fact]
    public async Task Real_helper_turns_speech_into_text()
    {
        if (Environment.GetEnvironmentVariable("VOICE_HELPER") is not { Length: > 0 } helper)
        {
            return;
        }

        var sound = Path.Combine(this._folder, "speech.aiff");
        Process.Start("/usr/bin/say", ["-v", "Zosia", "-o", sound, "Sprawdź proszę, czy na stronie działa formularz."])!.WaitForExit();
        var programs = new List<Process>();
        using var voice = this.New(socket => programs.Add(Process.Start(new ProcessStartInfo(helper, ["--socket", socket]) { Environment = { ["VOICE_FILE"] = sound } })!));
        for (var i = 0; i < 2; i++)
        {
            voice.Press("a", "pl-PL");
            await Until(voice, VoiceState.Listening, 15);
            voice.Release();
            Assert.Contains("formularz", (await Until(voice, VoiceState.Text, 15)).Text);
        }

        var program = Assert.Single(programs);
        voice.Dispose();
        Assert.True(program.WaitForExit(3000), "the helper ends with the plugin");
    }
}

#nullable enable
namespace AgentKeys.Core;

using System.Net.Sockets;
using System.Text;
using System.Text.Json;

public enum VoiceState
{
    Off,

    /// <summary>The helper starts, or finds its language.</summary>
    Starting,

    /// <summary>macOS asks the user for the microphone.</summary>
    Asking,

    /// <summary>The helper gets the speech model, once.</summary>
    Downloading,
    Listening,

    /// <summary>The key is up, and the speech becomes text.</summary>
    Working,

    /// <summary>The user reads the text. When nothing stops it, it goes to the agent after some seconds.</summary>
    Text,
    Sending,
    Sent,
    Problem,
}

/// <summary>What the voice of one agent page shows. Problem: microphone (not allowed), no-microphone, no-start, late, speech, silence,
/// early, download, system, helper, access, limit or send. Seconds: until the text goes. Percent: of the download.
/// CanSend: a short press on the microphone key sends the words at once.</summary>
public sealed record VoiceView(VoiceState State, string? AgentId = null, string Text = "", string Problem = "", TimeSpan Held = default, int Seconds = 0, int Percent = 0, bool CanSend = false);

/// <summary>
/// Talks to the microphone helper (src/Voice). The helper starts at the first press, not before, and ends some minutes after the
/// last one. Hold: it listens. Release: the text shows, and goes to the agent of this page when nothing stops it.
/// </summary>
/// <remarks>
/// The keypad does not always say that a key is up. But while the key is down, it repeats that 30 times a second. So silence
/// after a repeat is a release too. A keypad that gives only presses can use a second press.
/// </remarks>
public sealed class Voice(Action<string> startHelper, string folder, Func<string, string, Task<SendOutcome>>? send = null, Action<string>? log = null, Func<DateTime>? clock = null, bool supported = true) : IDisposable
{
    /// <summary>
    /// Makes the helper a program, when the service unpacked it without that right. After the helper ran once, macOS lets no other
    /// program change it, also not to the same rights, so a helper that is a program already is left alone. A problem here must
    /// not stop the keys: then only the voice is missing.
    /// </summary>
    public static bool CanRun(string program)
    {
        try
        {
            var mode = File.GetUnixFileMode(program);
            if (!mode.HasFlag(UnixFileMode.UserExecute))
            {
                File.SetUnixFileMode(program, mode | UnixFileMode.UserExecute);
            }

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static readonly TimeSpan ReadFor = TimeSpan.FromSeconds(3);

    /// <summary>
    /// A short press does not send in this time after the words show. A second tap after the release, or a tap on "Wait", can come
    /// just when they show. A person needs about half a second to see new words and to stop a finger that already moves.
    /// </summary>
    private static readonly TimeSpan SendAfter = TimeSpan.FromSeconds(0.8);
    private static readonly TimeSpan ShownWithin = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Shortest = TimeSpan.FromSeconds(0.4);

    /// <summary>A Bluetooth microphone can need some seconds to start. A recording shorter than this has no words of the user.</summary>
    private static readonly TimeSpan ShortestWords = TimeSpan.FromSeconds(0.6);
    /// <summary>In decibels. Also a quiet room is louder than this, so the microphone is muted or gives nothing.</summary>
    private const int NoSound = -70;
    private static readonly TimeSpan BeforeRepeats = TimeSpan.FromSeconds(0.9);
    private static readonly TimeSpan BetweenRepeats = TimeSpan.FromSeconds(0.4);

    /// <summary>macOS prepares the speech model at its first use, which can take half a minute. Later it is a moment.</summary>
    private static readonly TimeSpan LongestWork = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan ShowSent = TimeSpan.FromSeconds(3);

    /// <summary>Long enough to read a problem. Then the key shows its agent again.</summary>
    private static readonly TimeSpan ShowProblem = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan StartWithin = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan IdleFor = TimeSpan.FromMinutes(10);

    private readonly Func<DateTime> _now = clock ?? (() => DateTime.UtcNow);
    private readonly object _gate = new();
    private VoiceView _view = new(VoiceState.Off);
    private Session? _session;
    private DateTime _pressed;
    private DateTime _beat;

    /// <summary>When the microphone started, and for how long the user could talk before the release.</summary>
    private DateTime? _heardFrom;
    private TimeSpan _heardFor;
    private DateTime _since;
    private bool _down;
    private string _place = string.Empty;

    /// <summary>The words may go as soon as their key is drawn once more, see <see cref="Shown"/>.</summary>
    private DateTime? _due;

    /// <summary>The microphone key is down again while the words wait. A short press sends them, a hold records again.</summary>
    private DateTime? _again;
    private bool _watched;
    private bool _repeats;
    private string _locale = "en-US";
    private Timer? _timer;

    /// <summary>Each recording has its own number, so a late text cannot go to the agent of the next one.</summary>
    private int _number;

    public event Action? Changed;

    /// <summary>
    /// The user used the voice on the page of an agent, and it worked. Only then the keys of agents on the main page listen too,
    /// so for everybody else they work as before.
    /// </summary>
    public bool IsOn { get; private set; } = File.Exists(Path.Combine(folder, "voice.on"));

    public VoiceView View
    {
        get
        {
            lock (this._gate)
            {
                return this._view;
            }
        }
    }

    /// <summary>watched: the keypad repeats while the key is down, so <see cref="Beat"/> comes. place: the page or the key that shows the words. tapSends: a short press while the words wait sends them.</summary>
    public void Press(string agentId, string locale, bool watched = false, string place = "", bool tapSends = false)
    {
        Session? start;
        lock (this._gate)
        {
            if (tapSends && this._view.State == VoiceState.Text && this._view.AgentId == agentId && this._place == place)
            {
                if (this._due is null && this._again is null)
                {
                    (this._again, this._locale) = (this._now(), locale);
                    if (!watched)
                    {
                        this.TapLocked();
                    }
                }

                start = null;
            }
            else
            {
                start = this.PressLocked(agentId, locale, watched, place);
            }
        }

        this.Changed?.Invoke();
        this.Run(start);
    }

    private void Run(Session? start)
    {
        if (start is not null)
        {
            _ = Task.Run(() => this.RunAsync(start));
        }
    }

    private Session? PressLocked(string agentId, string locale, bool watched, string place)
    {
        Session? start = null;
        if (!supported)
        {
            this.SetLocked(new VoiceView(VoiceState.Problem, agentId, Problem: "system"));
            this._timer ??= new Timer(_ => this.Tick(), null, 100, 100);
        }
        else if (this._down)
        {
            this.ReleaseLocked(this._now());
        }
        else if (this._view.State is VoiceState.Working or VoiceState.Asking or VoiceState.Downloading or VoiceState.Sending)
        {
            return null;
        }
        else
        {
            (this._down, this._watched, this._repeats, this._locale, this._place) = (true, watched, false, locale, place);
            this._pressed = this._beat = this._now();
            this._number++;
            (this._heardFrom, this._heardFor) = (null, TimeSpan.Zero);
            this.SetLocked(new VoiceView(VoiceState.Starting, agentId));
            this._timer ??= new Timer(_ => this.Tick(), null, 100, 100);
            if (this._session is { Ready: true } session)
            {
                session.Send($"start {this._number} {locale}");
            }
            else if (this._session is null)
            {
                this._session = start = new Session();
            }
        }

        return start;
    }

    /// <summary>
    /// A short press on the microphone key while the words wait: their time is over now. They still go only when the keypad shows
    /// them once more, so only once, and never after "Clear" or from a page that is closed.
    /// </summary>
    private void TapLocked()
    {
        var early = this._again - this._since < SendAfter;
        this._again = null;
        if (!early && send is not null)
        {
            this._due = this._now();
            this._view = this._view with { Seconds = 0 };
        }
    }

    public void Release()
    {
        lock (this._gate)
        {
            if (this._again is not null)
            {
                this.TapLocked();
            }
            else if (this._down)
            {
                this.ReleaseLocked(this._now());
            }
            else
            {
                return;
            }
        }

        this.Changed?.Invoke();
    }

    /// <summary>The keypad says that the key is still down.</summary>
    public void Beat()
    {
        Session? start = null;
        lock (this._gate)
        {
            var again = this._again is not null;
            if (again)
            {
                // A hold, so the user wants to say it again.
                start = this.PressLocked(this._view.AgentId!, this._locale, true, this._place);
            }
            else if (!this._down)
            {
                return;
            }

            (this._beat, this._repeats) = (this._now(), true);
            if (!again)
            {
                return;
            }
        }

        this.Changed?.Invoke();
        this.Run(start);
    }

    /// <summary>
    /// The keypad asked for the picture with the words. It asks only for keys that it shows, and does not always say that a page is
    /// closed. So the words go only when this comes after their time is over: nothing goes that the user cannot stop any more.
    /// </summary>
    public void Shown(string place)
    {
        string agent, text;
        lock (this._gate)
        {
            if (this._due is null || this._view.State != VoiceState.Text || place != this._place)
            {
                return;
            }

            (agent, text) = (this._view.AgentId!, this._view.Text);
            this.SetLocked(this._view with { State = VoiceState.Sending });
        }

        // Not here: the keypad waits for its picture.
        _ = Task.Run(() =>
        {
            this.Changed?.Invoke();
            return this.SendAsync(agent, text);
        });
    }

    /// <summary>Ten times a second while something goes on: a release that the keypad did not report, and all that has a time limit.</summary>
    public void Tick()
    {
        var changed = false;
        lock (this._gate)
        {
            var now = this._now();
            var before = this._view;
            if (this._down && this._watched && now - this._beat > (this._repeats ? BetweenRepeats : BeforeRepeats))
            {
                this.ReleaseLocked(this._beat);
            }

            if (now - this._again > BeforeRepeats)
            {
                // The keypad did not report the release. A key that is still down would have repeated by now.
                this.TapLocked();
            }

            var waited = now - this._since;
            switch (this._view.State)
            {
                case VoiceState.Working when waited > LongestWork:
                case VoiceState.Starting when !this._down && waited > LongestWork:
                    // The helper hangs. The next press starts a new one.
                    this._session?.Dispose();
                    this._session = null;
                    this.SetLocked(this._view with { State = VoiceState.Problem, Problem = "speech" });
                    break;
                case VoiceState.Text when now - this._due > ShownWithin:
                    log?.Invoke("Spoken message: not sent, the keypad does not show it any more.");
                    this.SetLocked(new VoiceView(VoiceState.Off));
                    break;
                case VoiceState.Text when this._again is not null:
                    // The words wait until it is clear if this is a short press or a hold.
                    break;
                case VoiceState.Text when send is not null && (this._due is not null || waited >= ReadFor):
                    this._due ??= now;
                    this._view = this._view with { Seconds = 0 };
                    break;
                case VoiceState.Text when send is not null:
                    this._view = this._view with { Seconds = (int)Math.Ceiling((ReadFor - waited).TotalSeconds), CanSend = waited >= SendAfter };
                    break;
                case VoiceState.Sent when waited > ShowSent:
                    this.SetLocked(new VoiceView(VoiceState.Off));
                    break;
                case VoiceState.Problem when !this._down && waited > ShowProblem:
                    this.SetLocked(new VoiceView(VoiceState.Off));
                    break;
                case VoiceState.Off when !this._down:
                    this._timer?.Dispose();
                    this._timer = null;
                    break;
            }

            changed = before != this._view;
        }

        if (changed)
        {
            this.Changed?.Invoke();
        }
    }

    /// <summary>Forgets the text, and stops a recording.</summary>
    public void Clear()
    {
        lock (this._gate)
        {
            if (!this._down && this._view.State == VoiceState.Off)
            {
                return;
            }

            if (this._down || this._view.State is VoiceState.Listening or VoiceState.Working or VoiceState.Starting)
            {
                this._session?.Send("cancel");
            }

            // A message that is on its way cannot come back, so its result still shows.
            this._down = false;
            this._number++;
            if (this._view.State != VoiceState.Sending)
            {
                this.SetLocked(new VoiceView(VoiceState.Off));
            }
        }

        this.Changed?.Invoke();
    }

    public void Dispose()
    {
        lock (this._gate)
        {
            this._timer?.Dispose();
            this._timer = null;
            this._session?.Dispose();
            this._session = null;
            this._view = new VoiceView(VoiceState.Off);
        }
    }

    private void TurnOnLocked()
    {
        if (this.IsOn)
        {
            return;
        }

        this.IsOn = true;
        try
        {
            File.WriteAllText(Path.Combine(folder, "voice.on"), string.Empty);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"The voice setting cannot be saved: {e.GetType().Name}");
        }
    }

    private void SetLocked(VoiceView view)
    {
        if (view.State != this._view.State || view.State == VoiceState.Starting)
        {
            this._since = this._now();
            this._due = this._again = null;
        }

        this._view = view;
    }

    private void ReleaseLocked(DateTime at)
    {
        this._down = false;
        this._heardFor = at - (this._heardFrom ?? at);
        var view = this._view with { Held = at - this._pressed };
        if (view.State is not (VoiceState.Listening or VoiceState.Starting))
        {
            // macOS asks for the microphone or the speech model comes. The helper has nothing to stop.
            this._view = view;
        }
        else if (view.Held < Shortest)
        {
            // A tap has no words.
            this.SetLocked(view with { State = VoiceState.Problem, Problem = "early" });
            this._session?.Send("cancel");
        }
        else
        {
            // Without a helper yet, "ready" finds the key up.
            this.SetLocked(this._session is { Ready: true } ? view with { State = VoiceState.Working } : view);
            this._session?.Send("stop");
        }
    }

    private async Task SendAsync(string agentId, string text)
    {
        var outcome = await send!(agentId, text).ConfigureAwait(false);
        lock (this._gate)
        {
            if (this._view.State == VoiceState.Sending)
            {
                this.SetLocked(this._view with
                {
                    State = outcome == SendOutcome.Sent ? VoiceState.Sent : VoiceState.Problem,
                    Problem = outcome switch { SendOutcome.Sent => string.Empty, SendOutcome.NotAllowed => "access", SendOutcome.Limit => "limit", _ => "send" },
                });
            }
        }

        this.Changed?.Invoke();
    }

    private async Task RunAsync(Session session)
    {
        // Only this user can reach the socket. The helper itself checks that it talks to the Logi service.
        var path = Path.Combine(folder, $"voice-{Guid.NewGuid().ToString("N")[..8]}.sock");
        var problem = "helper";
        try
        {
            Directory.CreateDirectory(folder);
            using var server = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            server.Bind(new UnixDomainSocketEndPoint(path));
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            server.Listen(1);
            startHelper(path);
            using var limit = new CancellationTokenSource(StartWithin);
            using var socket = await server.AcceptAsync(limit.Token).ConfigureAwait(false);
            File.Delete(path);
            session.Socket = socket;
            using var reader = new StreamReader(new NetworkStream(socket), Encoding.UTF8);
            while (!session.Over)
            {
                using var idle = new CancellationTokenSource(IdleFor);
                if (await reader.ReadLineAsync(idle.Token).ConfigureAwait(false) is not { } line)
                {
                    break;
                }

                this.Take(session, line);
            }
        }
        catch (OperationCanceledException) when (session.Socket is not null)
        {
            problem = string.Empty; // not used for a while
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            log?.Invoke($"The voice helper stopped: {e.GetType().Name}");
        }
        finally
        {
            File.Delete(path);
        }

        lock (this._gate)
        {
            if (this._session != session)
            {
                return;
            }

            session.Dispose();
            (this._session, this._down) = (null, false);
            if (this._view.State is VoiceState.Starting or VoiceState.Asking or VoiceState.Downloading or VoiceState.Listening or VoiceState.Working && problem.Length > 0)
            {
                this.SetLocked(this._view with { State = VoiceState.Problem, Problem = problem });
            }
        }

        this.Changed?.Invoke();
    }

    private void Take(Session session, string line)
    {
        string? state, text, problem, id, percent, microphone;
        int? loudest;
        try
        {
            using var json = JsonDocument.Parse(line);
            string? Get(string name) => json.RootElement.TryGetProperty(name, out var value) ? value.GetString() : null;
            (state, text, problem, id, percent, microphone) = (Get("state"), Get("text"), Get("problem"), Get("id"), Get("percent"), Get("microphone"));
            loudest = int.TryParse(Get("loudest"), out var level) ? level : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return;
        }

        lock (this._gate)
        {
            if (this._session != session || (session.Ready && id != this._number.ToString()))
            {
                return;
            }

            if (state != "downloading" || this._view.State != VoiceState.Downloading)
            {
                // How loud it was and the kind of the microphone, but not the words.
                var kind = microphone is { Length: <= 12 } && microphone.All(letter => letter == '-' || char.IsAsciiLetterLower(letter)) ? $", {microphone}" : string.Empty;
                log?.Invoke($"Voice: {state ?? (text is null ? problem : "text")}{(loudest is null ? string.Empty : $", loudest {loudest} dB")}{kind}.");
            }

            switch (state)
            {
                case "ready" when !session.Ready:
                    session.Ready = true;
                    if (this._down)
                    {
                        session.Send($"start {this._number} {this._locale}");
                    }
                    else if (this._view.State == VoiceState.Starting)
                    {
                        // The key was up before the helper was there: nothing was heard.
                        this.SetLocked(this._view with { State = VoiceState.Problem, Problem = "early" });
                    }

                    break;
                case "ready" when this._view.State is VoiceState.Asking or VoiceState.Downloading:
                    this._down = false;
                    this.SetLocked(new VoiceView(VoiceState.Off));
                    break;
                case "asking":
                    this.SetLocked(this._view with { State = VoiceState.Asking });
                    break;
                case "downloading":
                    this.SetLocked(this._view with { State = VoiceState.Downloading, Percent = int.TryParse(percent, out var done) ? done : 0 });
                    break;
                case "listening" when this._down:
                    this._heardFrom = this._now();
                    this.SetLocked(this._view with { State = VoiceState.Listening });
                    break;
                case "working" when this._view.State == VoiceState.Listening:
                    // The longest recording is over.
                    this._down = false;
                    this._heardFor = this._now() - (this._heardFrom ?? this._now());
                    this.SetLocked(this._view with { State = VoiceState.Working });
                    break;
            }

            if (this._view.State == VoiceState.Working && text is not null)
            {
                var words = OpenBotClient.CleanLines(text);
                this.TurnOnLocked();
                this.SetLocked(words.Length == 0 ? this._view with { State = VoiceState.Problem, Problem = "silence" }
                    : this._view with { State = VoiceState.Text, Text = words, Seconds = (int)ReadFor.TotalSeconds });
            }
            else if (this._view.State is VoiceState.Starting or VoiceState.Asking or VoiceState.Downloading or VoiceState.Listening or VoiceState.Working && problem is not null)
            {
                this._down = false;
                this.SetLocked(this._view with
                {
                    State = VoiceState.Problem,
                    Problem = problem switch
                    {
                        "silence" when this._heardFor < ShortestWords => "late",
                        "silence" when loudest <= NoSound => "mute",
                        "speech" when this._heardFrom is null => "no-start",
                        _ => problem,
                    },
                });
            }
        }

        this.Changed?.Invoke();
    }

    private sealed class Session : IDisposable
    {
        public Socket? Socket { get; set; }

        public bool Ready { get; set; }

        public bool Over { get; private set; }

        public void Send(string line)
        {
            try
            {
                this.Socket?.Send(Encoding.UTF8.GetBytes(line + "\n"));
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException)
            {
                // The reader sees the end of the connection.
            }
        }

        public void Dispose()
        {
            this.Over = true;
            this.Socket?.Dispose();
        }
    }
}

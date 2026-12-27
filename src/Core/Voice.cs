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

    /// <summary>macOS gets the language for speech, once.</summary>
    Downloading,
    Listening,

    /// <summary>The key is up, and the speech becomes text.</summary>
    Working,
    Text,
    Problem,
}

/// <summary>What the voice of one agent page shows. Problem: microphone, language, speech, silence, system or helper.</summary>
public sealed record VoiceView(VoiceState State, string? AgentId = null, string Text = "", string Problem = "", TimeSpan Held = default);

/// <summary>
/// Talks to the microphone helper (src/Voice). The helper starts at the first press, not before, and ends some minutes after the
/// last one. Hold: it listens. Release: it gives the text. Without a release, the second press ends the recording.
/// </summary>
public sealed class Voice(Action<string> startHelper, string folder, Action<string>? log = null, Func<DateTime>? clock = null, bool supported = true) : IDisposable
{
    private static readonly TimeSpan StartWithin = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan IdleFor = TimeSpan.FromMinutes(10);

    private readonly Func<DateTime> _now = clock ?? (() => DateTime.UtcNow);
    private readonly object _gate = new();
    private VoiceView _view = new(VoiceState.Off);
    private Session? _session;
    private DateTime _pressed;
    private bool _down;
    private string _locale = "en-US";

    public event Action? Changed;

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

    public void Press(string agentId, string locale)
    {
        Session? start = null;
        lock (this._gate)
        {
            if (!supported)
            {
                this._view = new VoiceView(VoiceState.Problem, agentId, Problem: "system");
            }
            else if (this._down)
            {
                this.ReleaseLocked();
            }
            else if (this._view.State is VoiceState.Working or VoiceState.Asking or VoiceState.Downloading)
            {
                return;
            }
            else
            {
                (this._down, this._pressed, this._locale) = (true, this._now(), locale);
                this._view = new VoiceView(VoiceState.Starting, agentId);
                if (this._session is { Ready: true } session)
                {
                    session.Send("start " + locale);
                }
                else if (this._session is null)
                {
                    this._session = start = new Session();
                }
            }
        }

        this.Changed?.Invoke();
        if (start is not null)
        {
            _ = Task.Run(() => this.RunAsync(start));
        }
    }

    public void Release()
    {
        lock (this._gate)
        {
            if (!this._down)
            {
                return;
            }

            this.ReleaseLocked();
        }

        this.Changed?.Invoke();
    }

    /// <summary>Forgets the text, and stops a recording.</summary>
    public void Clear()
    {
        lock (this._gate)
        {
            if (this._down || this._view.State is VoiceState.Listening or VoiceState.Working or VoiceState.Starting)
            {
                this._session?.Send("cancel");
            }

            this._down = false;
            this._view = new VoiceView(VoiceState.Off);
        }

        this.Changed?.Invoke();
    }

    public void Dispose()
    {
        lock (this._gate)
        {
            this._session?.Dispose();
            this._session = null;
        }
    }

    private void ReleaseLocked()
    {
        this._down = false;
        var held = this._now() - this._pressed;
        this._view = this._view with { State = this._view.State == VoiceState.Listening ? VoiceState.Working : this._view.State, Held = held };
        if (this._view.State == VoiceState.Starting && this._session is { Ready: true })
        {
            this._view = this._view with { State = VoiceState.Working };
        }

        this._session?.Send("stop");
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
            if (this._view.State is not (VoiceState.Off or VoiceState.Text or VoiceState.Problem) && problem.Length > 0)
            {
                this._view = this._view with { State = VoiceState.Problem, Problem = problem };
            }
        }

        this.Changed?.Invoke();
    }

    private void Take(Session session, string line)
    {
        string? state, text, problem;
        try
        {
            using var json = JsonDocument.Parse(line);
            string? Get(string name) => json.RootElement.TryGetProperty(name, out var value) ? value.GetString() : null;
            (state, text, problem) = (Get("state"), Get("text"), Get("problem"));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return;
        }

        lock (this._gate)
        {
            if (this._session != session)
            {
                return;
            }

            log?.Invoke($"Voice: {state ?? (text is null ? problem : "text")}.");
            switch (state)
            {
                case "ready" when !session.Ready:
                    session.Ready = true;
                    if (this._down)
                    {
                        session.Send("start " + this._locale);
                    }
                    else if (this._view.State == VoiceState.Starting)
                    {
                        // The key was up before the helper was there: nothing was heard.
                        this._view = this._view with { State = VoiceState.Problem, Problem = "early" };
                    }

                    break;
                case "ready" when this._view.State is VoiceState.Asking or VoiceState.Downloading:
                    (this._down, this._view) = (false, new VoiceView(VoiceState.Off));
                    break;
                case "asking":
                    this._view = this._view with { State = VoiceState.Asking };
                    break;
                case "downloading":
                    this._view = this._view with { State = VoiceState.Downloading };
                    break;
                case "listening" when this._down:
                    this._view = this._view with { State = VoiceState.Listening };
                    break;
                case "working":
                    (this._down, this._view) = (false, this._view with { State = VoiceState.Working });
                    break;
            }

            if (this._view.State != VoiceState.Off && text is not null)
            {
                this._view = this._view with { State = VoiceState.Text, Text = OpenBotClient.CleanLines(text) };
            }
            else if (this._view.State != VoiceState.Off && problem is not null)
            {
                (this._down, this._view) = (false, this._view with { State = VoiceState.Problem, Problem = problem });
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

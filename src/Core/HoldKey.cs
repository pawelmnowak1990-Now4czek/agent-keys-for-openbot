#nullable enable
namespace AgentKeys.Core;

/// <summary>
/// Tells a short press from a hold, on the key of one agent. A short press opens the chat when the key goes up. A hold talks.
/// The keypad can lose a release, so without any other sign a press becomes a short press after a moment.
/// </summary>
public sealed class HoldKey(Action<string> shortPress, Action<string> hold, Action beat, Action release, TimeSpan? limit = null) : IDisposable
{
    private readonly object _gate = new();
    private readonly TimeSpan _limit = limit ?? TimeSpan.FromSeconds(0.9);
    private string? _key;
    private bool _held;
    private Timer? _timer;

    public void Down(string key)
    {
        lock (this._gate)
        {
            (this._key, this._held) = (key, false);
            this._timer?.Dispose();
            this._timer = new Timer(_ => this.Up(key), null, this._limit, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>The keypad says that the key is still down: once after half a second, and then again and again.</summary>
    public void StillDown(string key)
    {
        lock (this._gate)
        {
            if (this._key != key)
            {
                return;
            }

            this._timer?.Dispose();
            this._timer = null;
            if (this._held)
            {
                beat();
                return;
            }

            this._held = true;
        }

        hold(key);
        beat();
    }

    public void Up(string key)
    {
        bool held;
        lock (this._gate)
        {
            if (this._key != key)
            {
                return;
            }

            (held, this._key) = (this._held, null);
            this._timer?.Dispose();
            this._timer = null;
        }

        if (held)
        {
            release();
        }
        else
        {
            shortPress(key);
        }
    }

    public void Dispose()
    {
        lock (this._gate)
        {
            this._key = null;
            this._timer?.Dispose();
            this._timer = null;
        }
    }
}

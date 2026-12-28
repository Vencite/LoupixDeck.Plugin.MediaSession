namespace LoupixDeck.Plugin.MediaSession;

/// <summary>
/// Keeps the position moving between a source's reports. Spotify reports it only every few seconds, and
/// about four seconds late after a track change, so the clock starts the new track on its own.
/// </summary>
internal sealed class PlaybackClock
{
    private static readonly TimeSpan NearStart = TimeSpan.FromSeconds(5);
    private (string Track, TimeSpan Position, TimeSpan Duration, DateTimeOffset Updated)? _report;
    private TimeSpan _position, _duration;
    private DateTimeOffset _at;
    private bool _playing;
    private double _rate = 1;

    /// <summary>Duration is zero while it is unknown; the position may still run then.</summary>
    public (TimeSpan Position, TimeSpan Duration) Update(string track, bool playing, double rate,
        TimeSpan position, TimeSpan duration, DateTimeOffset updated, DateTimeOffset now)
    {
        var report = (track, position, duration, updated);
        if (_report is not { } last || (last.Position, last.Duration, last.Updated) != (position, duration, updated))
        {
            var age = now - updated;
            _position = playing && age > TimeSpan.Zero && age < duration ? position + age * rate : position;
            _duration = duration;
        }
        else
        {
            _position = Now(now);
            if (last.Track != track && _position > NearStart)
                // Still the previous track's report: start from zero until the new one arrives.
                (_position, _duration) = (TimeSpan.Zero, TimeSpan.Zero);
        }
        (_report, _at, _playing, _rate) = (report, now, playing, rate);
        _position = Limit(_position);
        return (_position, _duration);
    }

    public void Seek(TimeSpan position, DateTimeOffset now) => (_position, _at) = (Limit(position), now);

    private TimeSpan Now(DateTimeOffset now) => _playing && now > _at ? _position + (now - _at) * _rate : _position;

    private TimeSpan Limit(TimeSpan value) =>
        value < TimeSpan.Zero ? TimeSpan.Zero : _duration > TimeSpan.Zero && value > _duration ? _duration : value;
}

/// <summary>Shows a press at once, until the source reports it or the wait runs out.</summary>
internal sealed class ExpectedPlayback
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(3);
    private (MediaPlaybackState State, DateTimeOffset Until)? _expected;

    public void Toggled(MediaPlaybackState shown, DateTimeOffset now) => _expected =
        (shown == MediaPlaybackState.Playing ? MediaPlaybackState.Paused : MediaPlaybackState.Playing, now + Wait);

    public MediaPlaybackState Resolve(MediaPlaybackState reported, DateTimeOffset now)
    {
        if (_expected is not { } expected) return reported;
        if (reported != expected.State && now < expected.Until) return expected.State;
        _expected = null;
        return reported;
    }

    public void Clear() => _expected = null;
}

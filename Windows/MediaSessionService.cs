using System.Collections.Generic;
using Windows.Graphics.Imaging;
using Windows.Media.Control;
using Windows.Foundation;
using Windows.Storage.Streams;
using LoupixDeck.PluginSdk;
using LoupixDeck.Plugin.MediaSession.Commands;

namespace LoupixDeck.Plugin.MediaSession.Windows;

internal sealed class MediaSessionService : IDisposable
{
    private readonly object _sync = new();
    private readonly Dictionary<GlobalSystemMediaTransportControlsSession, SessionHandlers> _sessions =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<GlobalSystemMediaTransportControlsSession, ArtworkCache> _artwork =
        new(ReferenceEqualityComparer.Instance);
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private IPluginHost? _host;
    private GlobalSystemMediaTransportControlsSession? _selected;
    private MediaSnapshot _snapshot = MediaSnapshot.Empty;
    private readonly PlaybackClock _clock = new();
    private readonly ExpectedPlayback _expected = new();
    private object _dialKey = MediaSnapshot.Empty.DialKey;
    private int _disposed;
    private int _refreshRunning;
    private int _refreshPending;
    private long _refreshRevision;

    public MediaSnapshot Snapshot => Volatile.Read(ref _snapshot);

    public void Initialize(IPluginHost host)
    {
        _host = host;
        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        try
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            lock (_sync)
            {
                if (_disposed != 0) return;
                _manager = manager;
                manager.CurrentSessionChanged += OnCurrentSessionChanged;
                manager.SessionsChanged += OnSessionsChanged;
            }
            RequestRefresh();
            // Some external media keys don't produce a prompt session metadata event.
            _ = Task.Run(PollForMetadataChangesAsync);
        }
        catch (Exception)
        {
            Publish(MediaSnapshot.Empty, null);
        }
    }

    private void OnCurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender,
        CurrentSessionChangedEventArgs args) => RequestRefresh();

    private void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender,
        SessionsChangedEventArgs args) => RequestRefresh();

    private void OnMediaPropertiesChanged(GlobalSystemMediaTransportControlsSession sender,
        MediaPropertiesChangedEventArgs args) => RequestRefresh();

    private void OnPlaybackInfoChanged(GlobalSystemMediaTransportControlsSession sender,
        PlaybackInfoChangedEventArgs args)
    {
        // Show the new state now; the full refresh first waits for the title and may be restarted.
        UpdateLive(sender);
        RequestRefresh();
    }

    private void OnTimelineChanged(GlobalSystemMediaTransportControlsSession sender,
        TimelinePropertiesChangedEventArgs args) => UpdateLive(sender);

    /// <summary>Re-reads play state and position, which need no waiting, and redraws what changed.</summary>
    private void UpdateLive(GlobalSystemMediaTransportControlsSession session)
    {
        if (!ReferenceEquals(session, Volatile.Read(ref _selected))) return;
        bool playbackChanged;
        while (true)
        {
            var snapshot = Snapshot;
            var live = WithLiveState(snapshot, session);
            lock (_sync)
            {
                if (_disposed != 0 || !ReferenceEquals(session, _selected)) return;
                if (!ReferenceEquals(snapshot, _snapshot)) continue;
                playbackChanged = snapshot.Playback != live.Playback;
                Volatile.Write(ref _snapshot, live);
            }
            break;
        }
        RefreshDials();
        if (playbackChanged) RefreshTiles();
    }

    private void RefreshTiles()
    {
        try
        {
            var host = _host;
            host?.RequestButtonRefresh("MediaSession.NowPlaying");
            host?.RequestButtonRefresh("MediaSession.PlayPause");
        }
        catch (Exception) { }
    }

    /// <summary>Redraws the dials when their second, state or color changed. Paused media never changes, so it stays quiet.</summary>
    private void RefreshDials()
    {
        IPluginHost? host;
        lock (_sync)
        {
            object key = _snapshot.DialKey;
            if (_disposed != 0 || key.Equals(_dialKey)) return;
            _dialKey = key;
            host = _host;
        }
        try
        {
            host?.RequestButtonRefresh(SeekCommand.Name);
            host?.RequestButtonRefresh(TracksCommand.Name);
            host?.RequestButtonRefresh(TrackDialCommand.Name);
        }
        catch (Exception) { }
    }

    private async Task PollForMetadataChangesAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        var nextMetadataRefresh = DateTimeOffset.MinValue;
        while (Volatile.Read(ref _disposed) == 0 && await timer.WaitForNextTickAsync())
        {
            var selected = Volatile.Read(ref _selected);
            if (selected is null) continue;
            var snapshot = Snapshot;
            UpdateLive(selected);
            if (DateTimeOffset.UtcNow < nextMetadataRefresh) continue;
            nextMetadataRefresh = DateTimeOffset.UtcNow.AddSeconds(3);
            if (snapshot.ArtworkPixels is null)
            {
                RequestRefresh();
                continue;
            }

            try
            {
                var properties = await selected.TryGetMediaPropertiesAsync();
                if (Volatile.Read(ref _disposed) != 0 ||
                    !ReferenceEquals(Volatile.Read(ref _selected), selected)) continue;

                string sourceAppId = AppId(selected);
                var polled = MediaSnapshot.FromProperties(sourceAppId, properties.Title, properties.Artist,
                    properties.AlbumTitle, MediaPlaybackState.Unknown, null, null, 0, 0);
                bool changed;
                lock (_sync)
                {
                    if (_disposed != 0 || !ReferenceEquals(_selected, selected)) continue;
                    changed = !_snapshot.HasSameMetadata(polled);
                }
                if (changed) RequestRefresh();
            }
            catch (Exception) { }
        }
    }

    public string ListSources()
    {
        lock (_sync)
        {
            var ids = _sessions.Keys.Select(AppId).Where(id => id.Length > 0).Distinct().Order().ToArray();
            return ids.Length == 0 ? "No media sessions" : string.Join(Environment.NewLine, ids);
        }
    }

    private static string AppId(GlobalSystemMediaTransportControlsSession session)
    {
        try { return session.SourceAppUserModelId ?? ""; }
        catch (Exception) { return ""; }
    }

    public void RequestRefresh()
    {
        lock (_sync)
        {
            if (_disposed != 0) return;
            Interlocked.Increment(ref _refreshRevision);
            Interlocked.Exchange(ref _refreshPending, 1);
        }
        if (Interlocked.CompareExchange(ref _refreshRunning, 1, 0) == 0)
            _ = Task.Run(RefreshLoopAsync);
    }

    private async Task RefreshLoopAsync()
    {
        try
        {
            do
            {
                Interlocked.Exchange(ref _refreshPending, 0);
                var revision = Volatile.Read(ref _refreshRevision);
                try { await RefreshOnceAsync(revision); }
                catch (Exception) { }
            } while (Volatile.Read(ref _disposed) == 0 && Interlocked.Exchange(ref _refreshPending, 0) != 0);
        }
        finally
        {
            Interlocked.Exchange(ref _refreshRunning, 0);
            if (Volatile.Read(ref _disposed) == 0 && Interlocked.Exchange(ref _refreshPending, 0) != 0)
                RequestRefresh();
        }
    }

    private async Task RefreshOnceAsync(long revision)
    {
        var manager = _manager;
        if (manager is null || Volatile.Read(ref _disposed) != 0) return;

        GlobalSystemMediaTransportControlsSession[] sessions;
        try
        {
            sessions = manager.GetSessions().ToArray();
        }
        catch (Exception)
        {
            return;
        }

        GlobalSystemMediaTransportControlsSession? current;
        try { current = manager.GetCurrentSession(); }
        catch (Exception) { return; }
        if (current is not null && !sessions.Any(session => ReferenceEquals(session, current)))
            sessions = [.. sessions, current];
        try { UpdateSessionSubscriptions(sessions); }
        catch (Exception) { }
        if (Volatile.Read(ref _disposed) != 0) return;
        string? source = _host?.Settings.Get<string>("source")?.Trim();
        if (!string.IsNullOrEmpty(source))
        {
            sessions = sessions.Where(s => source.Equals(AppId(s), StringComparison.OrdinalIgnoreCase)).ToArray();
            if (current is null || !sessions.Contains(current)) current = sessions.FirstOrDefault();
        }
        var selection = await SessionRefresh.SelectAsync(sessions, current,
            session => Task.FromResult(MapPlayback(session.GetPlaybackInfo().PlaybackStatus)));
        var selected = selection.Session;
        if (selected is null)
        {
            Publish(MediaSnapshot.Empty, null, revision);
            return;
        }

        var selectedPlayback = selection.Playback;
        string sourceAppId = AppId(selected);
        try
        {
            var properties = await selected.TryGetMediaPropertiesAsync();
            MediaSnapshot previous;
            bool reuseArtwork;
            lock (_sync)
            {
                if (_disposed != 0 || revision != _refreshRevision) return;
                previous = _snapshot;
                reuseArtwork = properties.Thumbnail is not null && ReferenceEquals(_selected, selected);
                if (properties.Thumbnail is null) _artwork.Remove(selected);
            }

            var metadata = MediaSnapshot.FromProperties(sourceAppId, properties.Title,
                properties.Artist, properties.AlbumTitle, selectedPlayback, null, null, 0, 0);
            if (reuseArtwork) metadata = metadata.WithArtworkFrom(previous);
            Publish(metadata, selected, revision);
            if (properties.Thumbnail is not null && IsArtworkRefreshCurrent(selected, revision))
                _ = Task.Run(() => LoadArtworkAndPublishAsync(selected, properties.Thumbnail,
                    sourceAppId, properties.Title, properties.Artist, properties.AlbumTitle,
                    selectedPlayback, revision));
        }
        catch (Exception)
        {
            if (Volatile.Read(ref _disposed) == 0 && !ReferenceEquals(Volatile.Read(ref _selected), selected))
                Publish(MediaSnapshot.FromProperties(sourceAppId, null, null, null,
                    selectedPlayback, null, null, 0, 0), selected, revision);
        }
    }

    private void UpdateSessionSubscriptions(IReadOnlyCollection<GlobalSystemMediaTransportControlsSession> sessions)
    {
        lock (_sync)
        {
            if (_disposed != 0) return;
            var present = new HashSet<GlobalSystemMediaTransportControlsSession>(sessions, ReferenceEqualityComparer.Instance);
            foreach (var removed in _sessions.Keys.Where(session => !present.Contains(session)).ToArray())
            {
                var handlers = _sessions[removed];
                try { removed.MediaPropertiesChanged -= handlers.Properties; } catch (Exception) { }
                try { removed.PlaybackInfoChanged -= handlers.Playback; } catch (Exception) { }
                try { removed.TimelinePropertiesChanged -= handlers.Timeline; } catch (Exception) { }
                _sessions.Remove(removed);
                _artwork.Remove(removed);
            }
            foreach (var session in sessions)
            {
                if (_sessions.ContainsKey(session)) continue;
                TypedEventHandler<GlobalSystemMediaTransportControlsSession, MediaPropertiesChangedEventArgs> properties = OnMediaPropertiesChanged;
                TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs> playback = OnPlaybackInfoChanged;
                TypedEventHandler<GlobalSystemMediaTransportControlsSession, TimelinePropertiesChangedEventArgs> timeline = OnTimelineChanged;
                _sessions.Add(session, new(properties, playback, timeline));
                try
                {
                    session.MediaPropertiesChanged += properties;
                    session.PlaybackInfoChanged += playback;
                    session.TimelinePropertiesChanged += timeline;
                }
                catch (Exception)
                {
                    try { session.MediaPropertiesChanged -= properties; } catch (Exception) { }
                    try { session.PlaybackInfoChanged -= playback; } catch (Exception) { }
                    try { session.TimelinePropertiesChanged -= timeline; } catch (Exception) { }
                    _sessions.Remove(session);
                }
            }
        }
    }

    private async Task LoadArtworkAndPublishAsync(GlobalSystemMediaTransportControlsSession session,
        IRandomAccessStreamReference reference, string sourceAppId, string? title, string? artist,
        string? album, MediaPlaybackState playback, long revision)
    {
        var artwork = await ReadArtworkAsync(session, reference, revision);
        if (artwork is null)
        {
            return;
        }
        if (!IsArtworkRefreshCurrent(session, revision)) return;
        Publish(MediaSnapshot.FromProperties(sourceAppId, title, artist, album, playback,
            artwork.Bytes, artwork.Pixels, artwork.Width, artwork.Height)
            with { ArtworkColor = artwork.Color }, session, revision);
    }

    private async Task<ArtworkCache?> ReadArtworkAsync(
        GlobalSystemMediaTransportControlsSession session, IRandomAccessStreamReference? reference, long revision)
    {
        try
        {
        if (reference is null || !IsArtworkRefreshCurrent(session, revision)) return null;
        using var stream = await reference.OpenReadAsync();
        // ponytail: cap artwork at 8 MiB and 512 px to bound per-session memory; raise if devices need larger covers.
        if (stream.Size is 0 or > 8 * 1024 * 1024) return null;
        var bytes = new byte[(int)stream.Size];
        using (var reader = new DataReader(stream.GetInputStreamAt(0)))
        {
            await reader.LoadAsync((uint)bytes.Length);
            reader.ReadBytes(bytes);
        }

        lock (_sync)
        {
            if (!IsArtworkRefreshCurrentLocked(session, revision)) return null;
            if (_artwork.TryGetValue(session, out var cached) && bytes.AsSpan().SequenceEqual(cached.Bytes))
                return cached;
        }

        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        double scale = Math.Min(1d, 512d / Math.Max(decoder.OrientedPixelWidth, decoder.OrientedPixelHeight));
        var transform = new BitmapTransform
        {
            ScaledWidth = (uint)Math.Max(1, Math.Round(decoder.OrientedPixelWidth * scale)),
            ScaledHeight = (uint)Math.Max(1, Math.Round(decoder.OrientedPixelHeight * scale))
        };
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, transform,
            ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
        var bgra = data.DetachPixelData();
        int width = (int)transform.ScaledWidth;
        int height = (int)transform.ScaledHeight;
        var pixels = ArtworkMapping.FromBgra(bgra, width, height);
        var artwork = new ArtworkCache(bytes, pixels, width, height, ArtworkColor.Pick(pixels, width, height));

        lock (_sync)
        {
            if (!IsArtworkRefreshCurrentLocked(session, revision)) return null;
            _artwork[session] = artwork;
        }
        return artwork;
        }
        catch (Exception) { return null; }
    }

    private bool IsArtworkRefreshCurrent(GlobalSystemMediaTransportControlsSession session, long revision)
    {
        lock (_sync) return IsArtworkRefreshCurrentLocked(session, revision);
    }

    private bool IsArtworkRefreshCurrentLocked(GlobalSystemMediaTransportControlsSession session, long revision) =>
        _disposed == 0 && _refreshRevision == revision && ReferenceEquals(_selected, session);

    private MediaSnapshot WithLiveState(MediaSnapshot snapshot, GlobalSystemMediaTransportControlsSession session)
    {
        var playback = snapshot.Playback;
        double rate = 1;
        try
        {
            var info = session.GetPlaybackInfo();
            // Between tracks a source briefly reports Changing; keep what was shown.
            if (MapPlayback(info.PlaybackStatus) is var reported and not MediaPlaybackState.Unknown) playback = reported;
            rate = info.PlaybackRate is > 0 and var reportedRate ? reportedRate : 1;
        }
        catch (Exception) { }

        TimeSpan position = default, duration = default;
        DateTimeOffset updated = default;
        try
        {
            var timeline = session.GetTimelineProperties();
            duration = timeline.EndTime - timeline.StartTime;
            position = timeline.Position - timeline.StartTime;
            updated = timeline.LastUpdatedTime;
        }
        catch (Exception) { /* Some sources publish metadata without a timeline. */ }

        lock (_sync)
        {
            var now = DateTimeOffset.UtcNow;
            playback = _expected.Resolve(playback, now);
            if (duration <= TimeSpan.Zero)
                return snapshot with { Playback = playback, Duration = TimeSpan.Zero, Position = TimeSpan.Zero };
            string track = $"{snapshot.SourceAppId}\0{snapshot.Title}\0{snapshot.Artist}";
            (position, duration) = _clock.Update(track, playback == MediaPlaybackState.Playing, rate, position, duration, updated, now);
        }
        return snapshot with { Playback = playback, Duration = duration, Position = position };
    }

    public async Task SeekAsync(int ticks)
    {
        var session = Volatile.Read(ref _selected);
        if (session is null || ticks == 0) return;
        try
        {
            if (!session.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled) return;
            var timeline = session.GetTimelineProperties();
            var snapshot = WithLiveState(Snapshot, session);
            if (snapshot.Duration <= TimeSpan.Zero || !ReferenceEquals(session, Volatile.Read(ref _selected))) return;
            var target = timeline.StartTime + snapshot.SeekPosition(ticks);
            var min = timeline.StartTime;
            var max = timeline.EndTime;
            if (timeline.MaxSeekTime > timeline.MinSeekTime)
            {
                if (timeline.MinSeekTime > min) min = timeline.MinSeekTime;
                if (timeline.MaxSeekTime < max) max = timeline.MaxSeekTime;
            }
            if (max <= min) return;
            var ticksTarget = Math.Clamp(target.Ticks, min.Ticks, max.Ticks);
            if (!await session.TryChangePlaybackPositionAsync(ticksTarget))
            {
                _host?.Logger.Warn("The media session rejected seeking.");
                return;
            }
            lock (_sync) _clock.Seek(TimeSpan.FromTicks(ticksTarget) - timeline.StartTime, DateTimeOffset.UtcNow);
            UpdateLive(session);
        }
        catch (Exception ex) { _host?.Logger.Warn($"Seek failed ({ex.GetType().Name})."); }
    }

    public async Task PlayPauseAsync()
    {
        var session = Volatile.Read(ref _selected);
        if (session is null) return;
        try
        {
            var shown = Snapshot.Playback;
            if (await session.TryTogglePlayPauseAsync())
            {
                lock (_sync) _expected.Toggled(shown, DateTimeOffset.UtcNow);
                UpdateLive(session);
            }
        }
        catch (Exception) { }
        RequestRefresh();
    }

    public async Task SkipAsync(bool next)
    {
        var session = Volatile.Read(ref _selected);
        if (session is null) return;
        try
        {
            if (next) await session.TrySkipNextAsync();
            else await session.TrySkipPreviousAsync();
        }
        catch (Exception) { }
        RequestRefresh();
    }

    private void Publish(MediaSnapshot snapshot, GlobalSystemMediaTransportControlsSession? selected, long? revision = null)
    {
        IPluginHost? host;
        if (selected is not null) snapshot = WithLiveState(snapshot, selected);
        bool displayedContentChanged, sourceChanged;
        lock (_sync)
        {
            if (_disposed != 0 || (revision.HasValue && revision.Value != _refreshRevision)) return;
            sourceChanged = _snapshot.SourceAppId != snapshot.SourceAppId || _snapshot.HasActiveMedia != snapshot.HasActiveMedia;
            displayedContentChanged = sourceChanged || _snapshot.Playback != snapshot.Playback || !_snapshot.HasSameDisplayedContent(snapshot);
            if (!ReferenceEquals(_selected, selected)) _expected.Clear();
            Volatile.Write(ref _selected, selected);
            Volatile.Write(ref _snapshot, snapshot);
            host = _host;
        }
        RefreshDials();
        if (!displayedContentChanged || Volatile.Read(ref _disposed) != 0) return;
        try
        {
            if (sourceChanged) host?.RequestSettingsRefresh();
        }
        catch (Exception) { }
        RefreshTiles();
    }

    private static MediaPlaybackState MapPlayback(GlobalSystemMediaTransportControlsSessionPlaybackStatus status) => status switch
    {
        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => MediaPlaybackState.Playing,
        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => MediaPlaybackState.Paused,
        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped => MediaPlaybackState.Stopped,
        _ => MediaPlaybackState.Unknown
    };

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed != 0) return;
            Volatile.Write(ref _disposed, 1);
            var manager = _manager;
            if (manager is not null)
            {
                try { manager.CurrentSessionChanged -= OnCurrentSessionChanged; } catch (Exception) { }
                try { manager.SessionsChanged -= OnSessionsChanged; } catch (Exception) { }
            }
            foreach (var (session, handlers) in _sessions)
            {
                try { session.MediaPropertiesChanged -= handlers.Properties; } catch (Exception) { }
                try { session.PlaybackInfoChanged -= handlers.Playback; } catch (Exception) { }
                try { session.TimelinePropertiesChanged -= handlers.Timeline; } catch (Exception) { }
            }
            _sessions.Clear();
            _artwork.Clear();
            _manager = null;
            _host = null;
            _selected = null;
            Volatile.Write(ref _snapshot, MediaSnapshot.Empty);
        }
    }

    private sealed record SessionHandlers(
        TypedEventHandler<GlobalSystemMediaTransportControlsSession, MediaPropertiesChangedEventArgs> Properties,
        TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs> Playback,
        TypedEventHandler<GlobalSystemMediaTransportControlsSession, TimelinePropertiesChangedEventArgs> Timeline);

    private sealed record ArtworkCache(byte[] Bytes, uint[] Pixels, int Width, int Height, PluginColor? Color);
}

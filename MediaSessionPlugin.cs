using LoupixDeck.PluginSdk;
using LoupixDeck.Plugin.MediaSession.Commands;
using LoupixDeck.Plugin.MediaSession.Windows;

namespace LoupixDeck.Plugin.MediaSession;

public sealed class MediaSessionPlugin : LoupixPlugin, IPluginSettingsPage
{
    private readonly MediaSessionService _service = new();
    public override PluginMetadata Metadata { get; } = new()
    {
        Id = "mediasession",
        Name = "Media Session",
        Version = new Version(1, 0, 1),
        SdkVersion = SdkInfo.Version,
        Author = "Vencite",
        Description = "Show and control the current Windows media session from LoupixDeck.",
        Icon = ReadPluginIcon()
    };

    public override IEnumerable<IPluginCommand> GetCommands() =>
    [
        new NowPlayingCommand(() => _service.Snapshot, _service.PlayPauseAsync),
        new PlayPauseCommand(() => _service.Snapshot, _service.PlayPauseAsync),
        new SeekCommand(() => _service.Snapshot, _service.SeekAsync, _service.PlayPauseAsync),
        new TracksCommand(() => _service.Snapshot, _service.SkipAsync, _service.PlayPauseAsync,
            new SkipLock(() => Environment.TickCount64)),
        new TrackDialCommand(() => _service.Snapshot, _service.PlayPauseAsync),
        new TransportCommand(_service, TransportAction.Next),
        new TransportCommand(_service, TransportAction.Previous)
    ];

    public override IEnumerable<DialPresetDescriptor> GetDialPresets()
    {
        var tracks = new MenuCommandRef { CommandName = TracksCommand.Name };
        yield return new()
        {
            Id = "tracks", Name = "Tracks", Glyph = "\U000F040E",
            Actions = new Dictionary<RotaryAction, MenuCommandRef>
            {
                [RotaryAction.CounterClockwise] = tracks, [RotaryAction.Clockwise] = tracks, [RotaryAction.Press] = tracks
            }
        };
    }

    public IReadOnlyList<PluginSettingDescriptor> SettingsSchema =>
    [
        new() { Key = "session", Kind = PluginSettingKind.Heading,
            Label = _service.Snapshot.HasActiveMedia ? _service.Snapshot.SourceAppId : "No active session",
            Status = _service.Snapshot.HasActiveMedia ? PluginSettingStatus.Ok : PluginSettingStatus.None },
        new() { Key = "source", Label = "Source app ID", Kind = PluginSettingKind.Text, DefaultValue = "",
            Description = "Leave empty for automatic selection. Use List sources to find the exact Windows app ID." }
    ];

    public IReadOnlyList<PluginSettingAction> SettingsActions =>
    [
        new() { Label = "List sources", Invoke = () => Task.FromResult(_service.ListSources()) }
    ];

    public void OnSettingsSaved() => _service.RequestRefresh();

    public override void Initialize(IPluginHost host)
    {
        base.Initialize(host);
        _service.Initialize(host);
    }

    public override void Shutdown()
    {
        _service.Dispose();
        base.Shutdown();
    }

    private static byte[]? ReadPluginIcon()
    {
        using Stream? stream = typeof(MediaSessionPlugin).Assembly.GetManifestResourceStream(
            "LoupixDeck.Plugin.MediaSession.icon.png");
        if (stream is null) return null;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}

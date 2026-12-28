using LoupixDeck.Plugin.MediaSession.Windows;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.MediaSession.Commands;

internal enum TransportAction { Next, Previous }

internal sealed class TransportCommand(MediaSessionService service, TransportAction action) : IPluginCommand
{
    public ButtonTargets SupportedTargets => ButtonTargets.TouchButton | ButtonTargets.SimpleButton;

    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = $"MediaSession.{action}",
        Icon = action == TransportAction.Next ? "\U000F04AD" : "\U000F04AE",
        DisplayName = action == TransportAction.Next ? "Next" : "Previous",
        Group = "Media Session",
        ButtonLayout = new()
        {
            Mode = ButtonLayoutMode.Custom,
            Layers =
            [
                new() { Kind = ButtonLayerKind.Symbol, IconScale = 0.5, OffsetY = -12 },
                new() { Kind = ButtonLayerKind.Text, TextSize = 12, BoxWidth = 86, BoxHeight = 20, OffsetY = 26 }
            ]
        }
    };

    public Task Execute(CommandContext ctx) => service.SkipAsync(next: action == TransportAction.Next);
}

internal sealed class PlayPauseCommand(MediaSessionService service) : IDisplayImageCommand
{
    public ButtonTargets SupportedTargets => ButtonTargets.TouchButton | ButtonTargets.SimpleButton;
    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = "MediaSession.PlayPause", DisplayName = "Play / Pause", Group = "Media Session",
        Icon = "\U000F040C", ButtonLayout = new() { Mode = ButtonLayoutMode.None }
    };
    public Task Execute(CommandContext ctx) => service.PlayPauseAsync();
    public TimeSpan UpdateInterval => TimeSpan.FromSeconds(5);
    public bool RenderImage(CommandContext ctx, IRenderCanvas canvas)
    {
        var snapshot = service.Snapshot;
        canvas.Clear(PluginColor.Transparent);
        int size = Math.Min(canvas.Width, canvas.Height) * 2 / 3;
        canvas.DrawSymbol(snapshot.Playback == MediaPlaybackState.Playing ? "pause" : "play",
            (canvas.Width - size) / 2, (canvas.Height - size) / 2, size, size,
            snapshot.HasActiveMedia ? PluginColor.White : new PluginColor(120, 120, 120));
        return true;
    }
}

internal sealed class SeekCommand(MediaSessionService service) : IAdjustmentCommand
{
    public ButtonTargets SupportedTargets => ButtonTargets.RotaryEncoder;
    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = "MediaSession.Seek", DisplayName = "Seek", Group = "Media Session", Icon = "\U000F11F8"
    };
    public Task Execute(CommandContext ctx) => ApplyReset(ctx);
    public Task ApplyReset(CommandContext ctx) => service.PlayPauseAsync();
    public Task ApplyAdjustment(CommandContext ctx, int ticks) => service.SeekAsync(ticks);
    public AdjustmentValue? GetValue(CommandContext ctx)
    {
        var snapshot = service.Snapshot;
        return snapshot.Duration > TimeSpan.Zero
            ? new(snapshot.Position / snapshot.Duration, NowPlayingCommand.Clock(snapshot.Position)) : null;
    }
}

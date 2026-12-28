using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.MediaSession.Commands;

/// <summary>What a dial shows for the current media; always a value, or the host draws its large plain icon.</summary>
internal static class DialValue
{
    public static AdjustmentValue From(MediaSnapshot snapshot)
    {
        if (!snapshot.HasActiveMedia) return new(0, "–");
        return snapshot.Duration > TimeSpan.Zero
            ? new(Math.Clamp(snapshot.Position / snapshot.Duration, 0, 1), NowPlayingCommand.Clock(snapshot.Position))
            // The time can run before the source reports the new track's length.
            : new(0, snapshot.Position > TimeSpan.Zero ? NowPlayingCommand.Clock(snapshot.Position) : "");
    }
}

internal sealed class SeekCommand(Func<MediaSnapshot> getSnapshot, Func<int, Task> seek, Func<Task> playPause) : IAdjustmentCommand
{
    public const string Name = "MediaSession.Seek";
    public ButtonTargets SupportedTargets => ButtonTargets.RotaryEncoder;
    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = Name, DisplayName = "Seek", Group = "Media Session", Icon = "\U000F11F8"
    };
    public Task Execute(CommandContext ctx) => ApplyReset(ctx);
    public Task ApplyReset(CommandContext ctx) => playPause();
    public Task ApplyAdjustment(CommandContext ctx, int ticks) => seek(ticks);
    public AdjustmentValue? GetValue(CommandContext ctx) => DialValue.From(getSnapshot());
}

/// <summary>Turn for the previous or next track, press to play or pause.</summary>
internal sealed class TracksCommand(Func<MediaSnapshot> getSnapshot, Func<bool, Task> skip, Func<Task> playPause,
    SkipLock skipLock) : IAdjustmentCommand
{
    public const string Name = "MediaSession.Tracks";
    public ButtonTargets SupportedTargets => ButtonTargets.RotaryEncoder;
    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = Name, DisplayName = "Tracks", Group = "Media Session", Icon = "\U000F040E",
        Description = "Turn to change the track, press to play or pause."
    };
    public Task Execute(CommandContext ctx) => ApplyReset(ctx);
    public Task ApplyReset(CommandContext ctx) => playPause();
    public Task ApplyAdjustment(CommandContext ctx, int ticks) =>
        ticks != 0 && skipLock.TryEnter() ? skip(ticks > 0) : Task.CompletedTask;
    public AdjustmentValue? GetValue(CommandContext ctx) => DialValue.From(getSnapshot());
}

/// <summary>One quick spin changes one track: every step restarts the quiet time the next change waits for.</summary>
internal sealed class SkipLock(Func<long> milliseconds)
{
    private const long QuietMilliseconds = 400;
    private readonly Lock _sync = new();
    private long? _lastStep;

    public bool TryEnter()
    {
        lock (_sync)
        {
            long now = milliseconds();
            bool free = _lastStep is not { } last || now - last >= QuietMilliseconds;
            _lastStep = now;
            return free;
        }
    }
}

/// <summary>
/// Draws a dial's part of the side strip. The host shows it when this is the dial's strip tap command
/// and its "Look" is set to the strip tap button. Sizes follow the host's own arc, so it matches the other dials.
/// </summary>
internal sealed class TrackDialCommand(Func<MediaSnapshot> getSnapshot, Func<Task> playPause)
    : IDisplayImageCommand, IParameterFormCommand
{
    public const string Name = "MediaSession.TrackDial";
    private static readonly PluginColor DefaultColor = new(0xE1, 0xE3, 0xE8);

    // The dial editor, where the strip tap command is set, lists only commands for dials.
    public ButtonTargets SupportedTargets => ButtonTargets.RotaryEncoder | ButtonTargets.TouchButton;
    public TimeSpan UpdateInterval => TimeSpan.FromSeconds(1);
    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = Name, DisplayName = "Track dial", Group = "Media Session", Icon = "\U000F040E",
        Description = "Progress, play state and time for the side strip. Use it as a dial's strip tap command.",
        ButtonLayout = new() { Mode = ButtonLayoutMode.None },
        ParameterTemplate = "({Options})",
        Parameters = [new("Options", typeof(string)) { IsForm = true, DefaultValue = "{}" }]
    };

    public Task<ParameterForm?> GetForm(ParameterFormRequest request) => Task.FromResult<ParameterForm?>(new()
    {
        Fields =
        [
            new() { Name = "color", Label = "Color (#RRGGBB)", Kind = FormFieldKind.Text, Placeholder = "#E1E3E8",
                Value = request.Values.GetValueOrDefault("color", "") },
            new() { Name = "artworkColor", Label = "Color from artwork", Kind = FormFieldKind.Check,
                Description = "Uses the color above when the artwork is missing or has no clear color.",
                Value = request.Values.GetValueOrDefault("artworkColor", "false") }
        ]
    });

    public Task Execute(CommandContext ctx) => playPause();

    public bool RenderImage(CommandContext ctx, IRenderCanvas canvas)
    {
        if (canvas.Width <= 0 || canvas.Height <= 0) return false;
        var snapshot = getSnapshot();
        var options = ParameterFormValues.Parse(ctx.Parameters.FirstOrDefault());
        var color = ParseColor(options.GetValueOrDefault("color")) ?? DefaultColor;
        if (bool.TryParse(options.GetValueOrDefault("artworkColor"), out bool artwork) && artwork)
            color = snapshot.ArtworkColor ?? color;

        var value = DialValue.From(snapshot);
        bool playing = snapshot.Playback == MediaPlaybackState.Playing;
        bool text = !string.IsNullOrEmpty(value.Text);
        int middle = canvas.Width / 2;
        int arcTop = text ? 10 : (canvas.Height - 44) / 2;

        canvas.Clear(PluginColor.Transparent);
        Arc(1, new(0x30, 0x30, 0x30));
        if (value.Normalized > 0) Arc(value.Normalized, playing ? color : color with { A = 110 });
        canvas.DrawSymbol(playing ? "pause" : "play", middle - 7, arcTop + 13, 14, 18, color);
        if (text)
            canvas.DrawText(value.Text!, 0, arcTop + 45, canvas.Width, Math.Max(12, canvas.Height - arcTop - 47),
                DefaultColor, 11, TextHAlign.Center, TextVAlign.Middle, bold: true);
        return true;

        void Arc(double part, PluginColor tint) =>
            canvas.DrawArc(middle - 18, arcTop + 4, 36, 36, 135, (float)(270 * part), 4, tint);
    }

    private static PluginColor? ParseColor(string? value)
    {
        value = value?.Trim().TrimStart('#');
        return value?.Length == 6 && uint.TryParse(value, System.Globalization.NumberStyles.HexNumber, null, out uint rgb)
            ? new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb) : null;
    }
}

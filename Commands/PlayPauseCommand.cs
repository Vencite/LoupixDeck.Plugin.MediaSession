using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.MediaSession.Commands;

internal sealed class PlayPauseCommand(Func<MediaSnapshot> snapshotProvider, Func<Task> playPause)
    : IDisplayImageCommand, IParameterFormCommand
{
    public ButtonTargets SupportedTargets => ButtonTargets.TouchButton | ButtonTargets.SimpleButton;
    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = "MediaSession.PlayPause", DisplayName = "Play / Pause", Group = "Media Session",
        Icon = "\U000F040C", ButtonLayout = new() { Mode = ButtonLayoutMode.None },
        ParameterTemplate = "({Options})",
        Parameters = [new("Options", typeof(string)) { IsForm = true, DefaultValue = "{}" }]
    };
    public Task<ParameterForm?> GetForm(ParameterFormRequest request) => Task.FromResult<ParameterForm?>(new()
    {
        Fields = [new() { Name = "iconSize", Label = "Icon size", Kind = FormFieldKind.Slider,
            Minimum = 50, Maximum = 100, Step = 1, Value = request.Values.GetValueOrDefault("iconSize", "100") },
            ..ButtonOffset.Fields(request, "Icon")]
    });

    public Task Execute(CommandContext ctx) => playPause();
    public TimeSpan UpdateInterval => TimeSpan.FromSeconds(5);
    public bool RenderImage(CommandContext ctx, IRenderCanvas canvas)
    {
        var snapshot = snapshotProvider();
        canvas.Clear(PluginColor.Transparent);
        int size = Math.Min(canvas.Width, canvas.Height) * 2 / 3;
        var options = ParameterFormValues.Parse(ctx.Parameters.FirstOrDefault());
        if (int.TryParse(options.GetValueOrDefault("iconSize"), out int percent) && percent is >= 50 and <= 100)
            size = (size * percent + 50) / 100;
        var offset = ButtonOffset.Read(options, "icon");
        bool playing = snapshot.Playback == MediaPlaybackState.Playing;
        // DrawSymbol stretches to its box. Use the tight bounds of the two MDI glyphs.
        int width = (int)Math.Round(size * (playing ? 256d : 234d) / 298);
        canvas.DrawSymbol(playing ? "pause" : "play",
            (canvas.Width - width) / 2 + offset.X, (canvas.Height - size) / 2 + offset.Y, width, size,
            snapshot.HasActiveMedia ? PluginColor.White : new PluginColor(120, 120, 120));
        return true;
    }
}

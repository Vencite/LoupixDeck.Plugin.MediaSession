using System.Globalization;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.MediaSession.Commands;

internal enum NowPlayingLayout { ArtworkAndText, TextOnly, ArtworkOnly, FullBleed, Compact }

internal sealed class NowPlayingCommand(Func<MediaSnapshot> getSnapshot, Func<Task> playPause) : IDisplayImageCommand, IAnimatedDisplayCommand, IParameterFormCommand
{
    private const long TouchFeedbackHoldMilliseconds = 250;
    private readonly object _frameSync = new();
    private readonly Dictionary<string, RenderFrame> _lastFrames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _refreshBlockedUntil = new(StringComparer.Ordinal);

    private static readonly CommandParameter[] Parameters =
    [
        new("ShowArtwork", typeof(bool)) { DefaultValue = "true" },
        new("ShowTitle", typeof(bool)) { DefaultValue = "true" },
        new("ShowArtist", typeof(bool)) { DefaultValue = "true" },
        new("Layout", typeof(NowPlayingLayout)) { DefaultValue = nameof(NowPlayingLayout.ArtworkAndText) },
        new("ScrollTitle", typeof(bool)) { DefaultValue = "false" },
        new("ScrollArtist", typeof(bool)) { DefaultValue = "false" },
        new("ShowProgress", typeof(bool)) { DefaultValue = "false" },
        new("ShowTime", typeof(bool)) { DefaultValue = "false" },
        new("ShowPause", typeof(bool)) { DefaultValue = "false" },
        new("ScrollSpeed", typeof(int)) { DefaultValue = "24" },
        new("TextSize", typeof(int)) { DefaultValue = "13" },
        new("ArtistSize", typeof(int)) { DefaultValue = "0" },
        new("TimeSize", typeof(int)) { DefaultValue = "10" },
        new("Position", typeof(string)) { IsForm = true, DefaultValue = "{}" }
    ];

    public TimeSpan UpdateInterval => TimeSpan.FromMilliseconds(250);
    public ButtonTargets SupportedTargets => ButtonTargets.TouchButton;
    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = "MediaSession.NowPlaying",
        DisplayName = "Now Playing",
        Group = "Media Session",
        Icon = "\U000F040C",
        Description = "Show the current system media session; press to play or pause.",
        ParameterTemplate = "({ShowArtwork}, {ShowTitle}, {ShowArtist}, {Layout}, {ScrollTitle}, {ScrollArtist}, {ShowProgress}, {ShowTime}, {ShowPause}, {ScrollSpeed}, {TextSize}, {ArtistSize}, {TimeSize}, {Position})",
        ButtonLayout = new() { Mode = ButtonLayoutMode.None },
        Parameters = Parameters
    };

    public Task<ParameterForm?> GetForm(ParameterFormRequest request) => Task.FromResult<ParameterForm?>(new()
    {
        Fields = ButtonOffset.Fields(request, "Artwork", "Title", "Artist", "Time").ToArray()
    });

    public Task Execute(CommandContext ctx)
    {
        var key = FrameKey(ctx);
        if (key is not null)
        {
            // Let the host finish its ~100 ms press flash before replacing the image it captured.
            lock (_frameSync) _refreshBlockedUntil[key] = Environment.TickCount64 + TouchFeedbackHoldMilliseconds;
        }
        return playPause();
    }

    public int TargetFps => 20;

    public AnimationFrameInfo RenderAnimatedFrame(CommandContext ctx, IRenderCanvas canvas, AnimationFrameContext frame) =>
        Render(ctx, canvas, frame.Elapsed, frame.FrameNumber == 0)
            ? AnimationFrameInfo.Frame(frame.FrameNumber) : AnimationFrameInfo.Skip();

    public bool RenderImage(CommandContext ctx, IRenderCanvas canvas) =>
        Render(ctx, canvas, TimeSpan.FromMilliseconds(Environment.TickCount64), false);

    private bool Render(CommandContext ctx, IRenderCanvas canvas, TimeSpan elapsed, bool force)
    {
        if (IsRefreshBlocked(ctx)) return false;
        var snapshot = getSnapshot();
        var layout = ReadLayout(ctx);
        bool cover = layout is NowPlayingLayout.FullBleed or NowPlayingLayout.ArtworkOnly;
        bool artwork = layout is not (NowPlayingLayout.TextOnly or NowPlayingLayout.Compact) &&
            ReadBool(ctx, 0, true) && snapshot.ArtworkPixels is { Length: > 0 };
        bool text = layout != NowPlayingLayout.ArtworkOnly;
        string? title = text && (ReadBool(ctx, 1, true) || !snapshot.HasActiveMedia) ? snapshot.Title : null;
        string? artist = text && layout != NowPlayingLayout.Compact && ReadBool(ctx, 2, true) &&
            !string.IsNullOrWhiteSpace(snapshot.Artist) ? snapshot.Artist : null;
        bool timed = snapshot.Duration > TimeSpan.Zero;
        bool bar = timed && ReadBool(ctx, 6, layout == NowPlayingLayout.Compact);
        bool clock = timed && ReadBool(ctx, 7, false);
        bool paused = ReadBool(ctx, 8, false) && snapshot.Playback == MediaPlaybackState.Paused;
        int speed = Number(ctx, 9, 24, 5, 80);
        int timeSize = Number(ctx, 12, 10, 8, 18);
        int timeHeight = clock ? (int)Math.Ceiling(timeSize * 1.25) : 0;
        int bottom = canvas.Height - (bar ? 4 : 0) - timeHeight;
        int height = cover ? canvas.Height : Math.Max(1, (int)(bottom * 0.46));
        int top = artwork && !cover ? height + 4 : 4;
        if (paused) top = Math.Max(top, 23);
        int lines = (title is null ? 0 : 1) + (artist is null ? 0 : 1);
        int available = Math.Max(1, (bottom - top - 3) / Math.Max(1, lines));
        int size = Math.Min(Number(ctx, 10, 13, 8, 20), Math.Max(1, available * 4 / 5));
        int artistSize = Number(ctx, 11, 0, 0, 20);
        artistSize = artistSize == 0 ? Math.Min(size, Math.Max(8, size - 2))
            : Math.Min(Math.Max(8, artistSize), Math.Max(1, available * 4 / 5));
        int width = Math.Max(1, canvas.Width - 24);
        int titleOffset = Offset(title, ReadBool(ctx, 4, false), size, true);
        int artistOffset = Offset(artist, ReadBool(ctx, 5, false), artistSize, false);
        int progress = bar ? (int)Math.Clamp(canvas.Width * (snapshot.Position / snapshot.Duration), 0, canvas.Width) : -1;
        string? time = clock ? $"{Clock(snapshot.Position)} / {Clock(snapshot.Duration)}" : null;
        string position = Read(ctx, 13, "{}");
        var frame = new RenderFrame(layout, canvas.Width, canvas.Height, artwork ? snapshot.ArtworkPixels : null,
            title, artist, size, artistSize, timeSize, titleOffset, artistOffset, progress, time, paused, position);
        if (!force && IsUnchanged(ctx, frame)) return false;

        var values = ParameterFormValues.Parse(position);
        var image = ButtonOffset.Read(values, "artwork");
        var timer = ButtonOffset.Read(values, "time");
        canvas.Clear(PluginColor.Transparent);
        if (artwork)
        {
            DrawArtwork(canvas, snapshot, image.X, image.Y, canvas.Width, height, crop: cover);
            if (layout == NowPlayingLayout.FullBleed && lines > 0)
            {
                top = Math.Max(top, bottom - Math.Max(size, artistSize) * 3);
                canvas.FillRectangle(0, top, canvas.Width, canvas.Height - top, new PluginColor(0, 0, 0, 165));
            }
        }

        int lineHeight = Math.Max(1, (bottom - top - 3) / Math.Max(1, lines));
        if (title is not null) DrawLine(title, titleOffset, size, true, ButtonOffset.Read(values, "title"));
        if (artist is not null) DrawLine(artist, artistOffset, artistSize, false, ButtonOffset.Read(values, "artist"));
        if (time is not null)
            canvas.DrawText(time, timer.X, bottom + timer.Y, canvas.Width, timeHeight, PluginColor.White,
                Math.Min(timeSize, timeSize * canvas.Width / Math.Max(1, canvas.MeasureText(time, timeSize))), outlined: true);
        if (bar)
        {
            canvas.FillRectangle(0, canvas.Height - 3, canvas.Width, 3, new PluginColor(80, 80, 80));
            if (progress > 0) canvas.FillRectangle(0, canvas.Height - 3, progress, 3, PluginColor.White);
        }
        if (paused)
        {
            canvas.FillCircle(canvas.Width - 11, 11, 10, new PluginColor(0, 0, 0, 190));
            // The action a press runs, like the dial and the Play / Pause button.
            canvas.DrawSymbol("play", canvas.Width - 16, 4, 11, 14, PluginColor.White);
        }
        RememberFrame(ctx, frame);
        return true;

        int Offset(string? value, bool enabled, int font, bool bold)
        {
            if (!enabled || value is null) return -1;
            float length = canvas.MeasureText(value, font, bold);
            if (length <= width) return -1;
            int cycle = (int)Math.Ceiling(length) + 18;
            double seconds = elapsed.TotalSeconds % (cycle / (double)speed + 0.75);
            return (int)(Math.Max(0, seconds - 0.75) * speed);
        }

        void DrawLine(string value, int offset, int font, bool bold, ButtonOffset shift)
        {
            if (offset < 0)
            {
                if (canvas.MeasureText(value, font, bold) > width) value = Fit(value, canvas, width, font, bold);
                canvas.DrawText(value, 12 + shift.X, top + shift.Y, width, lineHeight, PluginColor.White, font,
                    TextHAlign.Center, TextVAlign.Middle, bold);
            }
            else
            {
                int length = (int)Math.Ceiling(canvas.MeasureText(value, font, bold));
                for (int x = 12 + shift.X - offset; x < canvas.Width; x += length + 18)
                    canvas.DrawText(value, x, top + shift.Y, length + 2, lineHeight, PluginColor.White, font,
                        TextHAlign.Left, TextVAlign.Middle, bold);
            }
            top += lineHeight;
        }
    }

    internal static string Clock(TimeSpan time) => time.TotalHours >= 1
        ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes}:{time.Seconds:00}";

    private static int Number(CommandContext ctx, int index, int fallback, int min, int max) =>
        int.TryParse(Read(ctx, index, ""), out int value) ? Math.Clamp(value, min, max) : fallback;

    private static string Fit(string value, IRenderCanvas canvas, int width, float fontSize, bool bold)
    {
        const string suffix = "…";
        var starts = StringInfo.ParseCombiningCharacters(value);
        int low = 0, high = starts.Length;
        while (low < high)
        {
            int middle = low + (high - low + 1) / 2;
            int end = middle == starts.Length ? value.Length : starts[middle];
            if (canvas.MeasureText(value[..end] + suffix, fontSize, bold) <= width) low = middle;
            else high = middle - 1;
        }
        int prefixEnd = low == starts.Length ? value.Length : starts[low];
        return low == 0 ? suffix : value[..prefixEnd].TrimEnd() + suffix;
    }

    private static bool ReadBool(CommandContext context, int index, bool fallback) =>
        bool.TryParse(Read(context, index, fallback ? "true" : "false"), out var value) ? value : fallback;

    private static string Read(CommandContext context, int index, string fallback) =>
        context.Parameters.Length > index ? context.Parameters[index] : fallback;

    private static NowPlayingLayout ReadLayout(CommandContext context) =>
        Enum.TryParse<NowPlayingLayout>(Read(context, 3, nameof(NowPlayingLayout.ArtworkAndText)), true, out var layout) &&
        Enum.IsDefined(layout)
            ? layout
            : NowPlayingLayout.ArtworkAndText;

    private bool IsUnchanged(CommandContext context, RenderFrame frame)
    {
        var key = FrameKey(context);
        if (key is null) return false;
        lock (_frameSync)
            return _lastFrames.TryGetValue(key, out var previous) && previous == frame;
    }

    private bool IsRefreshBlocked(CommandContext context)
    {
        var key = FrameKey(context);
        if (key is null) return false;
        lock (_frameSync)
        {
            if (!_refreshBlockedUntil.TryGetValue(key, out var until)) return false;
            if (Environment.TickCount64 < until) return true;
            _refreshBlockedUntil.Remove(key);
            return false;
        }
    }

    private void RememberFrame(CommandContext context, RenderFrame frame)
    {
        var key = FrameKey(context);
        if (key is null) return;
        lock (_frameSync) _lastFrames[key] = frame;
    }

    private static string? FrameKey(CommandContext context) => context.ButtonKey is { Length: > 0 } buttonKey
        ? $"{context.Device?.Slug}\0{buttonKey}"
        : null;


    private static void DrawArtwork(IRenderCanvas canvas, MediaSnapshot snapshot, int x, int y, int width, int height,
        bool crop = false)
    {
        if (snapshot.ArtworkPixels is not { Length: > 0 } pixels || snapshot.ArtworkWidth <= 0 || snapshot.ArtworkHeight <= 0)
            return;
        float scale = crop
            ? Math.Max((float)width / snapshot.ArtworkWidth, (float)height / snapshot.ArtworkHeight)
            : Math.Min((float)width / snapshot.ArtworkWidth, (float)height / snapshot.ArtworkHeight);
        int drawWidth = (int)(snapshot.ArtworkWidth * scale);
        int drawHeight = (int)(snapshot.ArtworkHeight * scale);
        canvas.PushTransform();
        canvas.Translate(x + (width - drawWidth) / 2, y + (height - drawHeight) / 2);
        canvas.Scale(scale, scale);
        canvas.DrawPixels(pixels, snapshot.ArtworkWidth, snapshot.ArtworkHeight);
        canvas.PopTransform();
    }

    private sealed record RenderFrame(NowPlayingLayout Layout, int CanvasWidth, int CanvasHeight,
        uint[]? ArtworkPixels, string? Title, string? Artist, int Size, int ArtistSize, int TimeSize, int TitleOffset, int ArtistOffset,
        int Progress, string? Time, bool Paused, string Position);

}

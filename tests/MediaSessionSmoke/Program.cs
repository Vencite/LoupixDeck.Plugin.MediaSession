using System.Globalization;
using LoupixDeck.Plugin.MediaSession;
using LoupixDeck.Plugin.MediaSession.Commands;
using LoupixDeck.PluginSdk;

var a = new FakeSession("a");
var b = new FakeSession("b");
var c = new FakeSession("c");

Assert(SessionSelection.Select([new(a, MediaPlaybackState.Playing), new(b, MediaPlaybackState.Paused)], b) == a,
    "A single playing session wins over a paused current session.");
Assert(SessionSelection.Select([new(a, MediaPlaybackState.Playing), new(b, MediaPlaybackState.Playing)], b) == b,
    "Current session wins when several are playing.");
Assert(SessionSelection.Select([new(a, MediaPlaybackState.Playing), new(b, MediaPlaybackState.Playing)], c) == a,
    "First playing session wins if current is not playing.");
Assert(SessionSelection.Select([new(a, MediaPlaybackState.Paused)], a) == a,
    "Current session is used when nothing is playing.");
Assert(SessionSelection.Select<FakeSession>([new(a, MediaPlaybackState.Playing)], null) == a,
    "A sole playing session works without a current session.");
Assert(SessionSelection.Select<FakeSession>([], null) is null, "No sessions selects no session.");
Assert(SessionSelection.Select([new(a, MediaPlaybackState.Paused)], c) == c,
    "Current session remains the fallback even if it is absent from the session list.");

var mapped = MediaSnapshot.FromProperties("app", "  Title  ", " Artist ", " Album ",
    MediaPlaybackState.Playing, null, null, 0, 0);
Assert(mapped.HasActiveMedia && mapped.Title == "Title" && mapped.Artist == "Artist" && mapped.Album == "Album",
    "Metadata mapping trims supplied values and tolerates missing artwork.");
Assert(mapped.HasSameMetadata(mapped with { Playback = MediaPlaybackState.Paused }) &&
       !mapped.HasSameMetadata(mapped with { Title = "Next title" }),
    "Metadata polling ignores playback-only changes and detects a new track.");
Assert(mapped.HasSameDisplayedContent(mapped with { Playback = MediaPlaybackState.Paused, Album = "Other album" }),
    "Playback and album changes alone do not invalidate the rendered button.");
var metadataUpdate = MediaSnapshot.FromProperties("app", "New title", "New artist", null,
    MediaPlaybackState.Playing, null, null, 0, 0).WithArtworkFrom(mapped);
Assert(metadataUpdate.Title == "New title" && metadataUpdate.ArtworkPixels == mapped.ArtworkPixels &&
       metadataUpdate.ArtworkBytes == mapped.ArtworkBytes,
    "Metadata can update immediately while reusing the previous session artwork.");
Assert(!mapped.HasSameDisplayedContent(mapped with { Artist = "Another artist" }),
    "A visible metadata change invalidates the rendered button.");
var missing = MediaSnapshot.FromProperties("app", " ", null, null, MediaPlaybackState.Paused, null, null, 0, 0);
Assert(missing.Title == "No title" && missing.Artist == "" && missing.Album == "" && missing.ArtworkBytes is null,
    "Missing metadata and artwork have safe values.");
Assert(!MediaSnapshot.Empty.HasActiveMedia && MediaSnapshot.Empty.Title == "No media",
    "Empty state represents no active media.");
Assert(ArtworkMapping.FromBgra([0x33, 0x22, 0x11, 0xff], 1, 1).SequenceEqual([0xff112233u]),
    "Windows BGRA artwork bytes map to the SDK ARGB pixel format.");

var failing = new FakeSession("broken", throws: true);
var changed = new FakeSession("changed", MediaPlaybackState.Playing);
var first = await SessionRefresh.SelectAsync([failing, changed], null, ReadPlayback);
Assert(first.Session == changed && first.Playback == MediaPlaybackState.Playing,
    "A failing session read does not block another session.");
changed.Playback = MediaPlaybackState.Paused;
var second = await SessionRefresh.SelectAsync([failing, changed], changed, ReadPlayback);
Assert(second.Session == changed && second.Playback == MediaPlaybackState.Paused,
    "A later refresh observes changed playback state.");

var renderSnapshot = MediaSnapshot.FromProperties("app", string.Concat(Enumerable.Repeat("🙂", 40)), null, null,
    MediaPlaybackState.Paused, [1, 2, 3], [0xff112233], 1, 1);
var playButton = new PlayPauseCommand(() => renderSnapshot, () => Task.CompletedTask);
var playCanvas = new RecordingCanvas(90, 90);
playButton.RenderImage(new CommandContext { Parameters = [], Host = null!, Target = ButtonTargets.TouchButton }, playCanvas);
Assert(playCanvas.IconSize == (47, 60), "Existing play buttons retain their size.");
playButton.RenderImage(new CommandContext { Parameters = ["""{"iconSize":50}"""], Host = null!, Target = ButtonTargets.TouchButton }, playCanvas);
Assert(playCanvas.IconSize == (24, 30), "Play button scales to half size.");
bool toggled = false;
var renderCommand = new NowPlayingCommand(() => renderSnapshot, () =>
{
    toggled = true;
    return Task.CompletedTask;
});
var renderContext = new CommandContext
{
    Parameters = ["true", "true", "false", "ArtworkAndText"],
    Target = ButtonTargets.TouchButton,
    Host = null!,
    ButtonKey = "now-playing-button"
};
var canvas = new RecordingCanvas(90, 90);
Assert(renderCommand.RenderImage(renderContext, canvas), "Now Playing returns a rendered button.");
Assert(canvas.PixelDraws == 1 && canvas.ArtworkDrawnAfterClear,
    "Artwork is drawn after the canvas is cleared.");
var unchangedCanvas = new RecordingCanvas(90, 90);
Assert(!renderCommand.RenderImage(renderContext, unchangedCanvas) && unchangedCanvas.PixelDraws == 0,
    "An unchanged frame does not replace the existing button bitmap.");
renderSnapshot = renderSnapshot with { Playback = MediaPlaybackState.Playing };
Assert(!renderCommand.RenderImage(renderContext, new RecordingCanvas(90, 90)),
    "A play/pause status change does not redraw an otherwise identical frame.");
renderSnapshot = renderSnapshot with { Title = "A different title" };
Assert(renderCommand.RenderImage(renderContext, new RecordingCanvas(90, 90)),
    "A visible title change redraws the button.");
Assert(canvas.PixelDraws == 1 && canvas.Text.All(draw => draw.Text is not ("Paused" or "Playing")),
    "Artwork renders without a redundant playback status label.");
var titleDraw = canvas.Text.First(draw => draw.Text.EndsWith('…')).Text;
Assert(HasValidSurrogates(titleDraw), "Long Unicode titles are shortened on text-element boundaries.");
var nowPlaying = new NowPlayingCommand(() => renderSnapshot, () => Task.CompletedTask);
Assert(nowPlaying.Descriptor.CommandName == "MediaSession.NowPlaying" &&
       nowPlaying.Descriptor.Parameters.Select(parameter => parameter.Name).SequenceEqual(
           ["ShowArtwork", "ShowTitle", "ShowArtist", "Layout", "ScrollTitle", "ScrollArtist", "ShowProgress", "ShowTime", "ShowPause", "ScrollSpeed", "TextSize", "ArtistSize", "TimeSize", "Position"]),
    "Now Playing keeps its command ID and declares stable parameter ordering.");
Assert(nowPlaying.Descriptor.Parameters[3].ParameterType.IsEnum &&
       Enum.GetNames(nowPlaying.Descriptor.Parameters[3].ParameterType).SequenceEqual(
           ["ArtworkAndText", "TextOnly", "ArtworkOnly", "FullBleed", "Compact"]),
    "Layout is a dropdown with the supported modes.");
Assert(nowPlaying.Descriptor.ButtonLayout?.Mode == ButtonLayoutMode.None, "No host placeholder layers.");
var track = renderSnapshot with { Title = "🙂e\u0301 long scrolling title", Position = TimeSpan.FromSeconds(30),
    Duration = TimeSpan.FromMinutes(2), Playback = MediaPlaybackState.Paused };
Assert(track.SeekPosition(2) == TimeSpan.FromSeconds(40) && track.SeekPosition(-100) == TimeSpan.Zero &&
    track.SeekPosition(100) == track.Duration, "Seek uses five-second steps within track bounds.");
var animated = new NowPlayingCommand(() => track, () => Task.CompletedTask);
var scrolling = new CommandContext { Host = null!, Target = ButtonTargets.TouchButton, ButtonKey = "scroll",
    Parameters = ["true", "true", "true", "FullBleed", "true", "false", "true", "true", "true"] };
var initial = new RecordingCanvas(90, 90);
var later = new RecordingCanvas(90, 90);
Assert(animated.RenderAnimatedFrame(scrolling, initial, new() { FrameNumber = 1 }).Drawn &&
    !animated.RenderAnimatedFrame(scrolling, initial, new() { FrameNumber = 2, Elapsed = TimeSpan.FromSeconds(0.5) }).Drawn,
    "The marquee holds its first frame without redrawing.");
animated.RenderAnimatedFrame(scrolling, later, new() { FrameNumber = 3, Elapsed = TimeSpan.FromSeconds(1) });
Assert(later.Text.First().X == initial.Text.First().X - 6 && later.Text.First().Text == track.Title &&
    later.Text.Any(t => t.Text == "0:30 / 2:00") && later.PixelDraws == 1 && later.Progress == 22 && !later.Pause && later.IconSize == (11, 14),
    "Pixel scrolling keeps Unicode intact and displays progress and pause.");
track = track with { Artist = "Artist" };
foreach (var layout in new[] { "ArtworkAndText", "FullBleed", "TextOnly" })
{
    var small = new RecordingCanvas(72, 72);
    animated.RenderImage(new CommandContext { Host = null!, Target = ButtonTargets.TouchButton,
        Parameters = ["true", "true", "true", layout, "false", "false", "true", "true", "true", "24", "20"] }, small);
    Assert(small.Text.Count == 3 && small.Text[0].Y >= 23 &&
        small.Text.Take(2).All(t => t.FontSize * 1.25 <= t.Height) &&
        small.Text[1].Y + small.Text[1].Height <= small.Text[2].Y,
        $"{layout} keeps large text clear of the pause badge and clock.");
}
var resized = new RecordingCanvas(180, 90);
animated.RenderImage(new CommandContext { Host = null!, Target = ButtonTargets.TouchButton,
    Parameters = ["false", "true", "true", "TextOnly", "false", "false", "false", "true", "false", "24", "12", "16", "14"] }, resized);
Assert(resized.Text.Select(t => t.FontSize).SequenceEqual([12f, 16f, 14f]), "Independent title, artist and clock sizes.");
var placement = await animated.GetForm(new ParameterFormRequest
{
    ParameterName = "Position", Parameters = [], Values = new Dictionary<string, string> { ["positioning"] = "true" }
});
Assert(placement!.Fields.Count == 9 && placement.Fields.Skip(1).All(f => f.Minimum == -90 && f.Maximum == 90),
    "Advanced mode provides four pairs of sliders.");
var original = new RecordingCanvas(90, 90);
var shifted = new RecordingCanvas(90, 90);
CommandContext Positioned(string json) => new() { Host = null!, Target = ButtonTargets.TouchButton, ButtonKey = "position",
    Parameters = ["true", "true", "true", "ArtworkAndText", "false", "false", "false", "true", "false", "24", "13", "0", "10", json] };
animated.RenderImage(Positioned("{}"), original);
animated.RenderImage(Positioned("""{"positioning":true,"titleX":4,"artistY":-2,"timeX":-3,"artworkY":5}"""), shifted);
Assert(shifted.TranslateY == original.TranslateY + 5 && shifted.Text[0].X == original.Text[0].X + 4 &&
    shifted.Text[1].Y == original.Text[1].Y - 2 && shifted.Text[2].X == original.Text[2].X - 3,
    "Position edits invalidate the frame and move only the selected content.");
track = track with { Duration = TimeSpan.Zero };
var live = new RecordingCanvas(90, 90);
animated.RenderImage(scrolling, live);
Assert(live.Progress == 0 && live.Text.All(t => !t.Text.Contains(" / ")), "No timing for live streams.");
await renderCommand.Execute(renderContext);
Assert(toggled, "Pressing Now Playing invokes its play/pause action.");
var pressedSnapshot = MediaSnapshot.FromProperties("app", "Before press", "Artist", null,
    MediaPlaybackState.Paused, null, null, 0, 0);
var pressCommand = new NowPlayingCommand(() => pressedSnapshot, () =>
{
    pressedSnapshot = pressedSnapshot with { Title = "After press" };
    return Task.CompletedTask;
});
var pressContext = new CommandContext
{
    Parameters = ["false", "true", "true", "TextOnly"],
    Target = ButtonTargets.TouchButton,
    Host = null!,
    ButtonKey = "pressed-button"
};
Assert(pressCommand.RenderImage(pressContext, new RecordingCanvas(90, 90)),
    "The press-feedback test starts with a rendered frame.");
var otherButtonContext = new CommandContext
{
    Parameters = pressContext.Parameters,
    Target = ButtonTargets.TouchButton,
    Host = null!,
    ButtonKey = "other-button"
};
Assert(pressCommand.RenderImage(otherButtonContext, new RecordingCanvas(90, 90)),
    "A second button keeps an independent rendered frame.");
await pressCommand.Execute(pressContext);
Assert(!pressCommand.RenderImage(pressContext, new RecordingCanvas(90, 90)),
    "A metadata redraw waits briefly after a tap so touch feedback can finish with its captured bitmap.");
Assert(pressCommand.RenderImage(otherButtonContext, new RecordingCanvas(90, 90)),
    "A different button can show changed metadata during the pressed button's feedback hold.");
await Task.Delay(270);
Assert(pressCommand.RenderImage(pressContext, new RecordingCanvas(90, 90)),
    "The updated frame renders after the touch feedback hold expires.");
var textOnly = new RecordingCanvas(96, 96);
var textOnlyContext = new CommandContext
{
    Parameters = ["true", "true", "true", "TextOnly"],
    Target = ButtonTargets.TouchButton,
    Host = null!
};
renderCommand.RenderImage(textOnlyContext, textOnly);
Assert(textOnly.PixelDraws == 0 && textOnly.Text.All(draw => draw.Text is not ("Paused" or "Playing")),
    "Text-only layout skips artwork and does not add a playback status label.");
var artworkOnly = new RecordingCanvas(90, 90);
var artworkOnlyContext = new CommandContext
{
    Parameters = ["true", "true", "true", "ArtworkOnly", "false", "false"],
    Target = ButtonTargets.TouchButton,
    Host = null!
};
renderCommand.RenderImage(artworkOnlyContext, artworkOnly);
Assert(artworkOnly.PixelDraws == 1 && artworkOnly.Text.Count == 0,
    "ArtworkOnly fills the tile with artwork and draws no text.");
var wideArtworkSnapshot = MediaSnapshot.FromProperties("app", "Wide image", null, null,
    MediaPlaybackState.Playing, null, new uint[16 * 9], 16, 9);
var croppedCanvas = new RecordingCanvas(90, 90);
new NowPlayingCommand(() => wideArtworkSnapshot, () => Task.CompletedTask)
    .RenderImage(artworkOnlyContext, croppedCanvas);
Assert(croppedCanvas.PixelDraws == 1 && croppedCanvas.ScaleX > 90f / 16 &&
       croppedCanvas.TranslateX < 0 && croppedCanvas.TranslateY == 0,
    "ArtworkOnly center-crops a landscape image to fill the square tile.");

foreach (var layout in Enum.GetNames<NowPlayingLayout>())
{
    foreach (var snapshot in new[] { renderSnapshot, renderSnapshot with { ArtworkPixels = null }, MediaSnapshot.Empty })
    {
        var backgroundCanvas = new RecordingCanvas(90, 90);
        var backgroundContext = new CommandContext
        {
            Parameters = ["true", "true", "true", layout],
            Target = ButtonTargets.TouchButton,
            Host = null!
        };
        new NowPlayingCommand(() => snapshot, () => Task.CompletedTask)
            .RenderImage(backgroundContext, backgroundCanvas);
        Assert(backgroundCanvas.ClearColor is { A: 0 },
            $"{layout} preserves the host background, including missing artwork and no media.");
    }
}

// Dial: skip lock, time text and strip drawing.
long now = 1000;
var skipLock = new SkipLock(() => now);
int skipped = 0;
var dialMedia = MediaSnapshot.Empty;
var tracks = new TracksCommand(() => dialMedia, next => { skipped += next ? 1 : -1; return Task.CompletedTask; },
    () => Task.CompletedTask, skipLock);
var dialContext = new CommandContext { Parameters = [], Host = null!, Target = ButtonTargets.RotaryEncoder };
await tracks.ApplyAdjustment(dialContext, 3);
Assert(skipped == 1, "The first step changes one track, however many ticks it carries.");
for (int i = 0; i < 10; i++) { now += 300; await tracks.ApplyAdjustment(dialContext, 1); }
Assert(skipped == 1, "A long spin stays one track because every step restarts the wait.");
now += 399; await tracks.ApplyAdjustment(dialContext, -1);
Assert(skipped == 1, "A step within 400 ms is ignored in both directions.");
now += 400; await tracks.ApplyAdjustment(dialContext, 0);
Assert(skipped == 1, "An empty step does nothing.");
await tracks.ApplyAdjustment(dialContext, -1);
Assert(skipped == 0, "After 400 ms of quiet the next step changes the track again.");

Assert(NowPlayingCommand.Clock(TimeSpan.FromSeconds(174)) == "2:54" && NowPlayingCommand.Clock(TimeSpan.FromSeconds(5)) == "0:05" &&
       NowPlayingCommand.Clock(new TimeSpan(1, 2, 45)) == "1:02:45", "Time has no leading zero and shows hours when needed.");
Assert(tracks.GetValue(dialContext) == new AdjustmentValue(0, "–"), "No player shows a dash.");
dialMedia = mapped;
Assert(tracks.GetValue(dialContext) == new AdjustmentValue(0, ""), "An unknown duration shows an empty arc without text.");
dialMedia = mapped with { Duration = TimeSpan.FromSeconds(348), Position = TimeSpan.FromSeconds(174) };
Assert(tracks.GetValue(dialContext) == new AdjustmentValue(0.5, "2:54"), "A known duration shows progress and time.");
Assert(dialMedia.DialKey == (dialMedia with { Position = TimeSpan.FromSeconds(174.6) }).DialKey &&
       dialMedia.DialKey != (dialMedia with { Position = TimeSpan.FromSeconds(175) }).DialKey &&
       dialMedia.DialKey != (dialMedia with { Playback = MediaPlaybackState.Paused }).DialKey,
    "Dials redraw once a second and on pause, not more often.");

var dial = new TrackDialCommand(() => dialMedia, () => Task.CompletedTask);
Assert(dial.SupportedTargets.HasFlag(ButtonTargets.RotaryEncoder), "The dial editor can offer the strip command.");
RecordingCanvas DrawDial(string options)
{
    var canvas = new RecordingCanvas(60, 90);
    dial.RenderImage(new CommandContext { Parameters = [options], Host = null!, Target = ButtonTargets.TouchButton }, canvas);
    return canvas;
}
var drawnDial = DrawDial("""{"color":"#FF0000"}""");
Assert(drawnDial.Pause && drawnDial.Arcs is [_, { Sweep: 135, Color: { R: 255, G: 0, B: 0, A: 255 } }] &&
       drawnDial.Text is [{ Text: "2:54" }] && drawnDial.Text[0].Y + drawnDial.Text[0].Height <= 90,
    "A playing dial shows pause, half an arc in the chosen color and the time.");
dialMedia = dialMedia with { Playback = MediaPlaybackState.Paused, ArtworkColor = new PluginColor(0, 200, 0) };
drawnDial = DrawDial("""{"color":"#FF0000"}""");
Assert(!drawnDial.Pause && drawnDial.Arcs[1].Color is { R: 255, A: < 255 }, "A paused dial shows play and a dimmed arc; artwork color is off.");
Assert(DrawDial("""{"color":"#FF0000","artworkColor":"true"}""").Arcs[1].Color is { R: 0, G: 200 }, "Artwork color is used when enabled.");
dialMedia = dialMedia with { ArtworkColor = null };
Assert(DrawDial("""{"color":"#FF0000","artworkColor":"true"}""").Arcs[1].Color.R == 255, "Without an artwork color the chosen one stays.");
dialMedia = MediaSnapshot.Empty;
Assert(DrawDial("{}") is { Arcs.Count: 1, Text: [{ Text: "–" }] }, "No player shows an empty arc and a dash.");

// Artwork color.
uint[] Fill(Func<int, uint> pixel) => Enumerable.Range(0, 64 * 64).Select(pixel).ToArray();
Assert(ArtworkColor.Pick(Fill(_ => 0xFF000000), 64, 64) is null && ArtworkColor.Pick(Fill(_ => 0xFFFFFFFF), 64, 64) is null &&
       ArtworkColor.Pick(Fill(i => i % 3 == 0 ? 0xFF808080 : 0xFF303030), 64, 64) is null && ArtworkColor.Pick([], 0, 0) is null,
    "Black and white or missing artwork gives no color.");
Assert(ArtworkColor.Pick(Fill(i => i / 64 < 40 ? 0xFFFFFFFF : i / 64 < 58 ? 0xFFE02020 : 0xFF2020E0), 64, 64) is { R: > 200, G: < 90, B: < 90 },
    "The larger saturated color wins over white and a smaller color.");
Assert(ArtworkColor.Pick(Fill(_ => 0xFF101060), 64, 64) is { } brightened && ArtworkColor.Contrast(brightened) >= 4.5 &&
       brightened.B > brightened.R, "A dark color is brightened and keeps its hue.");

// Position between reports, with the timing measured from Spotify.
var start = DateTimeOffset.UnixEpoch.AddDays(1);
DateTimeOffset At(double seconds) => start.AddSeconds(seconds);
TimeSpan Sec(double seconds) => TimeSpan.FromSeconds(seconds);
var clock = new PlaybackClock();
Assert(clock.Update("a", true, 1, Sec(217), Sec(219), At(0), At(1)) == (Sec(218), Sec(219)), "A report is moved on by its age.");
Assert(clock.Update("b", true, 1, Sec(217), Sec(219), At(0), At(1.5)) == (Sec(0), Sec(0)), "A new track starts at zero before its report.");
Assert(clock.Update("b", true, 1, Sec(217), Sec(219), At(0), At(4.5)) == (Sec(3), Sec(0)), "The time runs while the length is unknown.");
Assert(clock.Update("b", true, 1, Sec(2), Sec(138), At(4.5), At(5.5)) == (Sec(3), Sec(138)), "The first report of the new track takes over.");
Assert(clock.Update("b", false, 1, Sec(2), Sec(138), At(4.5), At(7.5)).Position == Sec(5) &&
       clock.Update("b", false, 1, Sec(2), Sec(138), At(4.5), At(60)).Position == Sec(5), "Pause holds the position.");
Assert(clock.Update("b", true, 1, Sec(2), Sec(138), At(4.5), At(61)).Position == Sec(5) &&
       clock.Update("b", true, 1, Sec(2), Sec(138), At(4.5), At(62)).Position == Sec(6), "Resuming does not skip the paused time.");
clock.Seek(Sec(100), At(62));
Assert(clock.Update("b", true, 1, Sec(2), Sec(138), At(4.5), At(63)).Position == Sec(101), "Seeking shows at once.");
Assert(clock.Update("b", true, 1, Sec(2), Sec(138), At(4.5), At(300)).Position == Sec(138), "The clock stops at the end.");
clock = new PlaybackClock();
clock.Update("a", true, 1, Sec(0), Sec(200), At(0), At(1));
Assert(clock.Update("b", true, 1, Sec(0), Sec(200), At(0), At(2)) == (Sec(2), Sec(200)), "A title that arrives after its report does not reset it.");
dialMedia = mapped with { Position = Sec(3) };
Assert(tracks.GetValue(dialContext) == new AdjustmentValue(0, "0:03"), "The time shows before the length is known.");

var expected = new ExpectedPlayback();
expected.Toggled(MediaPlaybackState.Playing, At(0));
Assert(expected.Resolve(MediaPlaybackState.Playing, At(1)) == MediaPlaybackState.Paused, "A press shows before the source reports it.");
Assert(expected.Resolve(MediaPlaybackState.Paused, At(2)) == MediaPlaybackState.Paused &&
       expected.Resolve(MediaPlaybackState.Playing, At(2.1)) == MediaPlaybackState.Playing, "After the report the source decides again.");
expected.Toggled(MediaPlaybackState.Playing, At(10));
Assert(expected.Resolve(MediaPlaybackState.Playing, At(13)) == MediaPlaybackState.Playing, "A press the source ignored is dropped.");

Console.WriteLine("Media Session smoke checks passed.");

static Task<MediaPlaybackState> ReadPlayback(FakeSession session) => session.throws
    ? Task.FromException<MediaPlaybackState>(new InvalidOperationException("Session disappeared."))
    : Task.FromResult(session.Playback);

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static bool HasValidSurrogates(string value)
{
    for (int i = 0; i < value.Length; i++)
    {
        if (char.IsHighSurrogate(value[i]))
        {
            if (i + 1 >= value.Length || !char.IsLowSurrogate(value[++i])) return false;
        }
        else if (char.IsLowSurrogate(value[i])) return false;
    }
    return true;
}

sealed class FakeSession(string id, MediaPlaybackState playback = MediaPlaybackState.Unknown, bool throws = false)
{
    public string Id { get; } = id;
    public MediaPlaybackState Playback { get; set; } = playback;
    public bool throws { get; } = throws;
}

sealed class RecordingCanvas(int width, int height) : IRenderCanvas
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public List<(string Text, int X, int Y, int Width, int Height, float FontSize)> Text { get; } = [];
    public int PixelDraws { get; private set; }
    public bool ArtworkDrawnAfterClear { get; private set; } = true;
    public float ScaleX { get; private set; } = 1;
    public float ScaleY { get; private set; } = 1;
    public float TranslateX { get; private set; }
    public float TranslateY { get; private set; }
    public PluginColor? ClearColor { get; private set; }
    public void Clear(PluginColor color) { _cleared = true; ClearColor = color; }
    public int Progress { get; private set; }
    public (int Width, int Height) IconSize { get; private set; }
    public bool Pause { get; private set; }
    public void FillRectangle(int x, int y, int width, int height, PluginColor color)
    {
        if (height == 3 && color == PluginColor.White) Progress = width;
    }
    public void DrawRectangle(int x, int y, int width, int height, int strokeWidth, PluginColor color) { }
    public void FillRoundedRectangle(int x, int y, int width, int height, int radius, PluginColor color) { }
    public void DrawRoundedRectangle(int x, int y, int width, int height, int radius, int strokeWidth, PluginColor color) { }
    public void FillCircle(int centerX, int centerY, int radius, PluginColor color) { }
    public void DrawCircle(int centerX, int centerY, int radius, int strokeWidth, PluginColor color) { }
    public void FillEllipse(int x, int y, int width, int height, PluginColor color) { }
    public void DrawEllipse(int x, int y, int width, int height, int strokeWidth, PluginColor color) { }
    public void DrawArc(int x, int y, int width, int height, float startAngle, float sweepAngle, int strokeWidth, PluginColor color) => Arcs.Add((sweepAngle, color));
    public List<(float Sweep, PluginColor Color)> Arcs { get; } = [];
    public void FillArc(int x, int y, int width, int height, float startAngle, float sweepAngle, PluginColor color) { }
    public void DrawLine(int x1, int y1, int x2, int y2, int strokeWidth, PluginColor color) { }
    public void DrawText(string text, int x, int y, int width, int height, PluginColor color, float fontSize,
        bool bold = false, bool italic = false, bool centered = true, bool outlined = false, PluginColor outlineColor = default) =>
        Text.Add((text, x, y, width, height, fontSize));
    public void DrawText(string text, int x, int y, int width, int height, PluginColor color, float fontSize,
        TextHAlign hAlign, TextVAlign vAlign, bool bold = false, bool italic = false, bool outlined = false,
        PluginColor outlineColor = default) => Text.Add((text, x, y, width, height, fontSize));
    public float MeasureText(string text, float fontSize, bool bold = false, bool italic = false) =>
        StringInfo.ParseCombiningCharacters(text).Length * fontSize;
    public void DrawSymbol(string symbolId, int x, int y, int width, int height, PluginColor tint) { IconSize = (width, height); Pause = symbolId == "pause"; }
    public void DrawSymbol(string symbolId, int x, int y, int width, int height, SymbolStyle style) { }
    public void DrawImage(byte[] imageBytes, int x, int y, int width, int height) { }
    public void DrawImage(byte[] imageBytes, int x, int y, int width, int height, byte opacity, PluginColor tint = default) { }
    public void DrawPixels(ReadOnlySpan<uint> pixels, int width, int height, int x = 0, int y = 0)
    {
        PixelDraws++;
        ArtworkDrawnAfterClear &= _cleared;
    }
    public void PushTransform() { }
    public void PopTransform() { }
    public void Translate(float dx, float dy) { TranslateX += dx; TranslateY += dy; }
    public void Rotate(float degrees) { }
    public void Scale(float sx, float sy) { ScaleX *= sx; ScaleY *= sy; }
    private bool _cleared;
}

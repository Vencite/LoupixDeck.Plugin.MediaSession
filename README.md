# Media Session for LoupixDeck

Show the current Windows media session on a [LoupixDeck](https://github.com/RadiatorTwo/LoupixDeck) touch button. Press the button to play or pause.

## Features

- Show artwork, title and artist from the selected Windows media session.
- Choose between five layouts with optional playback time, progress and pause indicator.
- Scroll long titles and artists in a continuous loop when enabled.
- Change tracks or seek with a dial, with live time on the side strip.
- Assign Next and Previous commands separately if wanted.

## Screenshots

Now Playing tile in the button editor:

![Now Playing tile showing artwork, title and artist in the LoupixDeck button editor](docs/images/now-playing-editor.png)

LoupixDeck overview with the Now Playing tile active:

![LoupixDeck overview with an active Now Playing tile](docs/images/now-playing-overview.png)

TextOnly layout with scrolling title and artist:

![Now Playing tile in TextOnly layout with scrolling title and artist](docs/images/now-playing-text-only.png)

ArtworkOnly layout:

![Now Playing tile in ArtworkOnly layout with artwork filling the button](docs/images/now-playing-artwork-only.png)

## Requirements

- Windows 10 version 2004 or later, or Windows 11.
- LoupixDeck 1.72.0 or later.
- A media source that publishes a Windows Global System Media Transport Controls session.

## Installation

Download the Windows ZIP from [GitHub Releases](https://github.com/Vencite/LoupixDeck.Plugin.MediaSession/releases) and install it from the LoupixDeck Plugins window. Enable the plugin for your device, then assign Now Playing to a touch button.

For local builds and dev deployment, see [DEVELOPMENT.md](DEVELOPMENT.md).

## Use

Add **Now Playing** to a touch button. Press it to toggle playback for the selected Windows media session. The optional **Next** and **Previous** commands skip tracks.

Use **Play / Pause** for a separate button with a live icon. The **Icon size** slider scales it from 50% to 100% of its original size. Assign **Seek** to a dial to move five seconds per step or press the dial to play or pause. Seeking requires a Windows media source that allows position changes.

The **Tracks** dial preset changes the track when you turn the dial and plays or pauses when you press it. One quick spin changes one track. Both Seek and Tracks show progress and time on the side strip. If the source doesn't report the track length, the arc stays empty.

To also get an icon that follows playback, open the dial settings, add **Track dial** as the strip tap command and set **Look** to **Strip tap button**. Its options set the color or take it from the artwork. Tapping the strip plays or pauses.

In plugin settings, **List sources** shows the Windows app IDs. Enter one in **Source app ID** and save to control only that app. Clear it to return to automatic selection. Sessions from different tabs can share an app ID.

## Button customization

Now Playing has these parameters in this order:

1. `ShowArtwork` - show artwork when available (default `true`). The `ArtworkOnly` layout center-crops artwork to fill the square button.
2. `ShowTitle` - show the track title (default `true`).
3. `ShowArtist` - show the artist (default `true`).
4. `Layout` - select a mode from the dropdown:
   - `ArtworkAndText` - artwork above the title and artist (default).
   - `TextOnly` - title and artist without artwork.
   - `ArtworkOnly` - artwork fills the whole button and is center-cropped to a square.
   - `FullBleed` - cropped artwork with a shaded text area.
   - `Compact` - title only, with room for progress.
5. `ScrollTitle` - scroll a long title instead of shortening it (default `false`).
6. `ScrollArtist` - scroll a long artist instead of shortening it (default `false`).
7. `ShowProgress` - show a progress bar when duration is known.
8. `ShowTime` - show elapsed and total time when available.
9. `ShowPause` - show a play badge while paused.
10. `ScrollSpeed` - 5 to 80 pixels per second, default 24.
11. `TextSize` - title size from 8 to 20, default 13.
12. `ArtistSize` - artist size from 8 to 20. The default 0 follows the title size.
13. `TimeSize` - playback time size from 8 to 18, default 10.

14. `Position` - enable **Advanced** to shift artwork, title, artist and time independently. Play / Pause offers the same option for its icon. Offsets range from -90 to 90 pixels. Positive X moves right and positive Y moves down. Content beyond the key is clipped.

Text shrinks when needed to fit the available space. For Next and Previous, edit the native Text layer.

Scrolling holds the first frame briefly before each loop. New Now Playing buttons start without extra host layers. Existing buttons retain their layers, which you can hide in the editor.

## Current limitations

The plugin reads Windows media sessions. Spotify Desktop, Chrome, Edge and YouTube are examples of sources that may publish one; the plugin has no special Spotify, browser or YouTube integration. If an app or website does not expose its media through Windows Global System Media Transport Controls, the plugin cannot show or control it. Artwork is optional and appears only when the source publishes it.

### Known Spotify artwork issue

Spotify may publish the track title and artist without artwork, leaving the button with text only. We have confirmed this issue: the Windows media session returns no thumbnail, even when the track has an album cover. The plugin retries every 3 seconds while artwork is missing, but it cannot retrieve a cover that Spotify has not made available through Windows. There is currently no fix within this plugin.

Workaround: skip to the previous or next track. In our testing, this made Spotify publish artwork again.

## Development

See [DEVELOPMENT.md](DEVELOPMENT.md) for building, smoke checks, local deployment and release packaging.

## License

See [LICENSE](LICENSE).

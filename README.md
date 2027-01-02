<p align="center">
  <img src="icon.png" alt="Media Session logo" width="128">
</p>

<h1 align="center">Media Session for LoupixDeck</h1>

<p align="center">
  <a href="https://github.com/Vencite/LoupixDeck.Plugin.MediaSession/releases"><img src="https://img.shields.io/github/v/release/Vencite/LoupixDeck.Plugin.MediaSession?style=flat-square&label=version&color=2fb398" alt="Latest version"></a>
  <a href="https://github.com/RadiatorTwo/LoupixDeck"><img src="https://img.shields.io/badge/LoupixDeck-1.72%2B-2a2a32?style=flat-square" alt="LoupixDeck 1.72 or later"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-2a2a32?style=flat-square" alt="Windows 10 and 11">
  <a href="https://github.com/Vencite/LoupixDeck.Plugin.MediaSession/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/Vencite/LoupixDeck.Plugin.MediaSession/ci.yml?branch=main&style=flat-square&label=CI" alt="CI status"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-2a2a32?style=flat-square" alt="MIT license"></a>
</p>

See what is playing on Windows and control it from your [LoupixDeck](https://github.com/RadiatorTwo/LoupixDeck).

The cover, title and time are on the keys. Press to play or pause, turn a dial to seek or change the track.

![A track is playing on the deck, then it is moved forward, skipped and paused](docs/images/now-playing.webp)

It works with apps that share their media with Windows, such as Spotify, Chrome and Edge. There is no account to connect.

**Jump to:** [Install](#install) · [Now Playing](#now-playing) · [Dials](#dials) · [Choose the app](#choose-the-app) · [Something doesn't work?](#something-doesnt-work)

## Install

You need Windows 10 version 2004 or later, or Windows 11, and LoupixDeck 1.72.0 or later.

1. In LoupixDeck, open the Plugins window and install **Media Session** from the store. You can also download the ZIP from [Releases](https://github.com/Vencite/LoupixDeck.Plugin.MediaSession/releases) and install it there.
2. Turn the plugin on for your deck.
3. Put **Now Playing** on a touch key and play something.

## What you get

| Action | Where | What it does |
| --- | --- | --- |
| **Now Playing** | Touch key | Shows the media. Press to play or pause |
| **Play / Pause** | Key | An icon that follows the playback. You can change its size |
| **Next**, **Previous** | Key | Change the track |
| **Seek** | Dial | Turn to move 5 seconds per step, press to play or pause |
| **Tracks** | Dial | Turn to change the track, press to play or pause |
| **Track dial** | Side strip | Progress, play state and time beside the dial |

## Now Playing

Choose one of five layouts:

![The five layouts: ArtworkAndText, TextOnly, ArtworkOnly, FullBleed and Compact](docs/images/layouts.png)

You can also scroll long titles, show the progress and time, and show a play icon while the media is paused.

<details>
<summary><b>All options</b></summary>

| Option | Default | What it does |
| --- | --- | --- |
| `ShowArtwork` | on | Shows the cover when there is one |
| `ShowTitle` | on | Shows the title |
| `ShowArtist` | on | Shows the artist |
| `Layout` | `ArtworkAndText` | One of the five layouts above |
| `ScrollTitle` | off | Scrolls a long title instead of shortening it |
| `ScrollArtist` | off | Scrolls a long artist name instead of shortening it |
| `ShowProgress` | off | Shows a progress bar when the length is known |
| `ShowTime` | off | Shows the elapsed and total time |
| `ShowPause` | off | Shows a play icon while the media is paused |
| `ScrollSpeed` | 24 | 5 to 80 pixels per second |
| `TextSize` | 13 | Size of the title, 8 to 20 |
| `ArtistSize` | 0 | Size of the artist, 8 to 20. 0 follows the title |
| `TimeSize` | 10 | Size of the time, 8 to 18 |
| `Position` | | Turn on **Advanced** to move the cover, title, artist and time separately, from -90 to 90 pixels |

Text gets smaller when it has to fit. **Play / Pause** can move its icon in the same way.

</details>

## Dials

**Seek** and **Tracks** show the progress and time on the side strip. One quick spin of **Tracks** changes one track.

To get the colored dials from the animation:

1. Open the dial settings and add **Track dial** as the strip tap command.
2. Set **Look** to **Strip tap button**.
3. Pick a color, or turn on **Color from artwork** to take it from the cover.

Now you can also tap the strip to play or pause.

## Choose the app

The plugin follows the app that is playing. To control only one app, open the plugin settings, press **List sources** and copy its ID to **Source app ID**. Clear the field to go back to automatic.

Tabs of the same browser can share one ID.

## Something doesn't work?

- **The deck shows "No media".** The app or website doesn't share its media with Windows, so the plugin can't see it.
- **Spotify shows no cover.** Sometimes Spotify doesn't give Windows the cover. The plugin tries again every 3 seconds. If it stays empty, skip to the next or previous track. That helped in our tests.
- **The dial has no progress.** The app doesn't report the length of the track.
- **Seek does nothing.** The app has to allow changing the position. Not every app does.
- **Something covers the Now Playing key.** Keys made with an older version keep their old layers. Hide them in the button editor.

## License

[MIT](LICENSE). To build the plugin yourself, see [DEVELOPMENT.md](DEVELOPMENT.md).

The pictures are drawn with the plugin's own code. The tracks and covers are made up, and the keys in the animation have a dark gray background set in LoupixDeck.

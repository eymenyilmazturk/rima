<div align="center">

<img src="docs/logo.png" width="112" alt="Rima logo">

# Rima

**A mini player with synced lyrics for the music app you already use.**

[![Download](https://img.shields.io/badge/download-latest_release-c06bd6)](https://github.com/eymenyilmazturk/rima/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

<img src="docs/hero.png" width="860" alt="Rima's three sizes: medium with the cover, lyrics, and a small strip">

</div>

Rima shows what's playing on your PC, scrolls the lyrics in time with the song and gets out of the way when you don't need it. It works with Spotify, Apple Music and any other app that shows up in the Windows media controls. There is no account to connect.

## Features

- **Synced lyrics** that scroll with the song. Click a line to jump to it.
- **Three sizes:** a small strip, a medium view with the cover, and a lyrics view.
- **Appears when music plays** and hides when it stops, when other windows cover it, or while a full-screen app is open. Each of these can be turned off.
- **Full control:** play, skip, seek, shuffle, repeat, and the system volume.
- **Colors from the cover** fill the background.
- **You choose the source:** all music apps, browsers too, or just one app.
- **English and Turkish** interface.

<div align="center">
<img src="docs/lyrics.gif" width="300" alt="Lyrics scrolling in time with a song">
</div>

## Install

1. Download **Rima-x.y.z-Setup.exe** from the [latest release](https://github.com/eymenyilmazturk/rima/releases/latest).
2. Run it. It installs for your user only, so it doesn't need administrator rights.
3. Play something. Rima lives in the system tray: click its icon to show the player, right-click for the menu and settings.

Prefer not to install? Unzip **Rima-x.y.z-portable.zip** anywhere and run `Rima.exe`. It keeps its settings in the same folder.

> **Windows may show a SmartScreen warning** because the app isn't signed with a paid certificate. Choose *More info*, then *Run anyway*. You can also read the source and [build it yourself](#build-from-source).

**Requirements:** 64-bit Windows 10 version 1903 or later, or Windows 11.

To remove Rima, uninstall it from *Settings > Apps* like any other app.

## Keyboard shortcuts

These work while the player has focus.

| Key | Action |
| --- | --- |
| <kbd>Space</kbd> | Play or pause |
| <kbd>N</kbd> / <kbd>P</kbd> | Next / previous song |
| <kbd>←</kbd> / <kbd>→</kbd> | Back / forward 5 seconds |
| <kbd>L</kbd> | Show or hide lyrics |
| <kbd>M</kbd> | Switch to or from the small strip |

## Settings

<img src="docs/settings.png" width="760" alt="Rima's settings window">

Installed copies store their settings in `%APPDATA%\Rima\settings.ini`. If lyrics run early or late with your app or headphones, adjust the timing on the *Lyrics* page.

## Privacy

Lyrics come from [LRCLIB](https://lrclib.net), a free and open lyrics archive. To find them, Rima sends the song's title, artist, album and duration to LRCLIB. It makes no other connections, and you can turn off the lyrics search in the settings.

Lyrics belong to their respective owners. Rima doesn't include any and only keeps them in memory while it runs.

## Build from source

You need nothing but Windows itself, since the script uses the C# compiler that ships with .NET Framework 4.8:

```powershell
git clone https://github.com/eymenyilmazturk/rima.git
cd rima
powershell -ExecutionPolicy Bypass -File build.ps1
```

This creates `build\Rima.exe`. To also build the installer and the portable zip, install [Inno Setup 6](https://jrsoftware.org/isinfo.php) and add `-Package`.

The compiler supports C# 5, so newer language features such as `$"..."` and `?.` won't build.

| File | What it does |
| --- | --- |
| `Media.cs`, `Apps.cs` | Follows and controls the Windows media sessions |
| `Lyrics.cs`, `LyricsView.cs` | Finds, parses and scrolls the lyrics |
| `PlayerWindow.cs`, `Skin.xaml` | The player in its three sizes |
| `Presence.cs` | Decides when the player shows or hides |
| `Ui.cs`, `Theme.xaml` | Settings window and tray menu |

## Contributing

Bug reports and ideas are welcome in the [issues](https://github.com/eymenyilmazturk/rima/issues). If something goes wrong, `error.log` next to `settings.ini` usually says why. Please check it for personal details, such as folder names, before posting it.

Wrong or missing lyrics can be fixed for everyone on [LRCLIB](https://lrclib.net).

## See also

[Tini](https://github.com/eymenyilmazturk/tini), a desktop audio visualizer that pairs nicely with Rima.

## License

[MIT](LICENSE)

Rima is an independent project and is not affiliated with Spotify, Apple or LRCLIB.

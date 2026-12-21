<img src="assets/aven-128.png" alt="Aven Video Player" width="60">

# Aven Video Player

A local movie and music player for Windows x64. Pick up a series where you left off, check a scene on the timeline or keep a small video window above your work. Playback works offline without an account.

## Windows x64 · 5.0.0 RC2

**[Download the Windows installer](https://github.com/praxavvv-eng/vanta-player/releases/download/v5.0.0-rc.2/Aven-Video-Player-5.0.0-rc.2-Windows-x64-Setup.exe)** · [Portable ZIP](https://github.com/praxavvv-eng/vanta-player/releases/download/v5.0.0-rc.2/Aven-Video-Player-5.0.0-rc.2-Windows-x64-Portable.zip) · [Source](https://github.com/praxavvv-eng/vanta-player/releases/download/v5.0.0-rc.2/Aven-Video-Player-5.0.0-rc.2-Source.zip) · [SHA-256](https://github.com/praxavvv-eng/vanta-player/releases/download/v5.0.0-rc.2/SHA256SUMS.txt)

[Release notes](https://github.com/praxavvv-eng/vanta-player/releases/tag/v5.0.0-rc.2) · [Windows checks and 188 tests](https://github.com/praxavvv-eng/vanta-player/actions/workflows/build-windows.yml?query=branch%3Av5.0.0-rc.2) · [Previous versions](https://github.com/praxavvv-eng/vanta-player/releases)

Close Aven and run the downloaded **Setup.exe**. Keep your previous installation folder and the same Windows account. You can upgrade from V4 in place. For portable use, extract the whole ZIP and run **VantaPlayer.exe**. Both editions include .NET and VLC and use the same settings and history. The installer is unsigned. If Windows asks which player to use, choose Aven Video Player in Default apps.

![Timeline preview with subtitles](docs/screenshots/Preview.png)

## Continue watching

Home keeps your latest title within reach. Open Library to see other episodes, progress, missing files and favorites. Hover over a title to read the full file path.

![Continue Watching with sample episodes](docs/screenshots/Library.png)

## Watching

- Drop a movie and its subtitle file together or choose **Open File**. **Open Folder** builds an episode queue.
- Click or drag the timeline. Adjust the jump interval and preview setting under **Settings → Playback**.
- Use **More → Mini-player** to shrink the same window. Drag its title and press Escape to return.
- Videos open maximized. Double-click the picture to enter or leave fullscreen. Hold the picture for 2× and release to return to your speed.
- Move anywhere over fullscreen video or press Tab to show controls. On upgrade this default switches on once. You can choose bottom-edge reveal again under Playback.
- Choose subtitles from the playback row. Text styling briefly reloads video. Use Library for earlier files, playlists and favorites.

[Home](docs/screenshots/Home.png) · [Resume](docs/screenshots/Continue.png) · [Maximized video](docs/screenshots/Maximized.png) · [Maximized library](docs/screenshots/LibraryMax.png) · [Settings](docs/screenshots/Settings.png) · [Fullscreen](docs/screenshots/Fullscreen.png) · [Mini-player](docs/screenshots/Mini.png) · [Subtitles](docs/screenshots/Subtitles.png)

| Key | Action |
| --- | --- |
| Ctrl+O / Ctrl+Shift+O | Open file / folder |
| Space | Pause or resume |
| Left / Right | Seek one interval, initially 5 seconds |
| Shift+Left / Right | Seek 30 seconds |
| F / Esc | Enter or leave fullscreen |
| A / S | Cycle audio / subtitle tracks |
| N / P | Next / previous |

## Compatibility and limits

Targets Windows 10 and 11 x64. Tested on Windows 11 and hosted Windows with short generated clips. Windows 10, long 4K sessions and mixed display scaling still need testing. Styled and image subtitles may ignore appearance controls. Some sources only provide a timestamp preview. See [test results](DEVELOPMENT_STATUS.md) and the [user guide](docs/USER-GUIDE.md).

## Development

Build on Windows with .NET SDK 10.0.405, PowerShell 7 and Inno Setup 6. Run `dotnet restore --locked-mode` and `pwsh ./scripts/build-windows.ps1`. The WPF desktop client uses LibVLCSharp and SQLite. See [build instructions](docs/GITHUB-SETUP.md), [test plan](docs/TESTING.md) and [release history](CHANGELOG.md).

[Report an issue](https://github.com/praxavvv-eng/vanta-player/issues) with steps, app version, Windows version, scaling and media format. Omit private paths and media.

The original [personal-use license](LICENSE.txt) remains unchanged. See [third-party notices](THIRD-PARTY-LICENSES.md).

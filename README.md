<img src="assets/aven-128.png" alt="Aven" width="60">

# Aven 4

A local movie and music player for Windows x64. Pick up a series where you left off, check a scene on the timeline or keep a small video window above your work. Playback works offline without an account.

## Windows x64 · 4.0.0 RC1

**[Download the Windows installer](https://github.com/praxavvv-eng/vanta-player/releases/download/v4.0.0-rc.1/Aven-4.0.0-rc.1-Windows-x64-Setup.exe)** · [Portable ZIP](https://github.com/praxavvv-eng/vanta-player/releases/download/v4.0.0-rc.1/Aven-4.0.0-rc.1-Windows-x64-Portable.zip) · [Source](https://github.com/praxavvv-eng/vanta-player/releases/download/v4.0.0-rc.1/Aven-4.0.0-rc.1-Source.zip) · [SHA-256](https://github.com/praxavvv-eng/vanta-player/releases/download/v4.0.0-rc.1/SHA256SUMS.txt)

[Release notes](https://github.com/praxavvv-eng/vanta-player/releases/tag/v4.0.0-rc.1) · [Windows build and 182 tests](https://github.com/praxavvv-eng/vanta-player/actions/runs/50613705705) · [Previous versions](https://github.com/praxavvv-eng/vanta-player/releases)

Close VANTA Player and run **Setup.exe** using your previous installation folder. There is no need to uninstall Version 3. For portable use, extract the whole ZIP and run **VantaPlayer.exe**. Both editions include .NET and VLC and use the same settings and history. The installer is unsigned.

![Timeline preview on a generated movie](docs/screenshots/Preview.png)

## Watching

- Drop a movie and its subtitle file together or choose **Open File**. **Open Folder** builds an episode queue.
- Click or drag the timeline. Adjust the jump interval and preview setting under **Settings → Playback**.
- Use **More → Mini-player** to shrink the same window. Drag its title and press Escape to return.
- Move near the bottom or press Tab for fullscreen controls. Hold the picture to speed up and release to restore your speed.
- Choose subtitles from the playback row. Text styling briefly reloads video. Use Library for earlier files, playlists and favorites.

[Home](docs/screenshots/Home.png) · [Settings](docs/screenshots/Settings.png) · [Fullscreen](docs/screenshots/Fullscreen.png) · [Mini-player](docs/screenshots/Mini.png) · [Subtitles](docs/screenshots/Subtitles.png)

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

Aven is a working name. VANTA’s [personal-use license](LICENSE.txt) remains unchanged. See [third-party notices](THIRD-PARTY-LICENSES.md).

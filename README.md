<img src="assets/vanta-512.png" width="66" alt="VANTA">

# VANTA Player

A native Windows player for local video, music and subtitles. Open a file, drop a folder, or return to a saved position. No account or network connection is required for playback.

**[Windows x64 downloads](https://github.com/praxavvv-eng/vanta-player/releases)** · [Guide](docs/USER-GUIDE.md) · [Changes](CHANGELOG.md) · [Test coverage](DEVELOPMENT_STATUS.md)

## [3.0 Immersive Edition · Release candidate 2](https://github.com/praxavvv-eng/vanta-player/releases/tag/v3.0.0-rc.2)

[Windows x64 installer](https://github.com/praxavvv-eng/vanta-player/releases/download/v3.0.0-rc.2/VANTA-3.0.0-rc.2-Windows-x64-Setup.exe) · [Portable ZIP](https://github.com/praxavvv-eng/vanta-player/releases/download/v3.0.0-rc.2/VANTA-3.0.0-rc.2-Windows-x64-Portable.zip) · [Source](https://github.com/praxavvv-eng/vanta-player/releases/download/v3.0.0-rc.2/VANTA-3.0.0-rc.2-Source.zip) · [SHA-256](https://github.com/praxavvv-eng/vanta-player/releases/download/v3.0.0-rc.2/SHA256SUMS.txt)

[Windows build and tests](https://github.com/praxavvv-eng/vanta-player/actions/runs/50482885846) · [All versions](https://github.com/praxavvv-eng/vanta-player/releases)

For Windows 10 or 11 x64, pick the file ending in **Setup.exe**. Close an older VANTA window, double-click the installer and follow the prompts. The installer is unsigned.

For a portable copy, extract the entire **Portable.zip** and open **VantaPlayer.exe**. Keep the libvlc folder alongside it. Both editions include the runtime and share per-user settings and history. The Source archive is for developers.

![Home screen](docs/screenshots/Home.png)

## While watching

Move toward the bottom of the screen or press Tab to show fullscreen controls. Arrow keys show a brief time change. Hold the picture to accelerate and release to return to your previous speed. Adjust text size in the subtitle menu. This briefly reloads seekable video, and styled or bitmap subtitles may retain their original appearance.

| Action | Default |
| --- | --- |
| Open file or folder | Ctrl+O or Ctrl+Shift+O |
| Pause or resume | Space |
| Seek by one interval | Left or Right |
| Seek by 30 seconds | Shift+Left or Shift+Right |
| Fullscreen or exit | F or Esc |
| Audio or subtitle track | A or S |
| Mute | M |

### Interface captures

[Windowed](docs/screenshots/Playback.png) · [Fullscreen](docs/screenshots/Fullscreen.png) · [Subtitles](docs/screenshots/Subtitles.png) · [Settings](docs/screenshots/Settings.png)

![Fullscreen playback with text subtitles](docs/screenshots/Fullscreen.png)

[Seek feedback at 150% subtitle size](docs/screenshots/Jump.png) · [Temporary 2× speed](docs/screenshots/Hold.png)

Playback captures come from the RC2 Windows test with the generated Orbit clip. After resizing, a caption may disappear until playback advances or you seek. Physical pointer, mixed-DPI and prolonged playback checks are still pending.

## Development

The WPF desktop project uses .NET 10 and MVVM. Core contains timing and input rules. Playback serializes native LibVLC work. Data stores history and preferences in SQLite. See the [Windows build guide](docs/GITHUB-SETUP.md) and [test checklist](docs/TESTING.md). For issue reports, include the version, Windows build, display scaling, format and steps to reproduce. Omit private paths and media.

## License

Public visibility does not grant reuse rights. [VANTA's personal-use license](LICENSE.txt) remains unchanged. See [third-party notices and outstanding review](THIRD-PARTY-LICENSES.md).

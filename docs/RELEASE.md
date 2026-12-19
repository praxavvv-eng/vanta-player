## Windows x64 preview

RC2 refreshes the VLC text renderer when changing size and fits the initial window to smaller desktops.

Download **Setup.exe** for a normal installation. Close the previous player, run Setup and open a local file. For portable playback extract the entire Portable archive. Both builds are unsigned and include .NET and VLC. Checksums are provided separately.

### Immersive playback

- Fullscreen uses a single thin edge row. Move near the bottom or press Tab to reveal it.
- Arrow keys accumulate a short time indicator while leaving hidden controls alone. Set the interval and pointer preference in Playback.
- The timeline uses thumb-aware input and checks VLC time after a seek.
- Subtitle size, reset and delay are available during playback. Size changes briefly reload seekable media.

### Evaluation scope

Tested with generated local media on Windows 11 x64 and a GitHub-hosted Windows runner. Windows 10, touchpad behavior, multi-monitor scaling and extended playback remain unverified. Styled and image subtitles may ignore sizing. Some devices may take several seconds to initialize the bundled plugins on first launch.

This is a release candidate. Previous previews remain available in Releases. The existing personal-use license applies.

# Development status - VANTA Player 1.0.0

Last updated: first complete source drop.

## What exists
All eight stages of the plan have produced code: solution + architecture, AMOLED design system, LibVLC playback layer,
subtitles/audio/speed/hold-to-speed/display modes/shortcuts, SQLite library + resume + playlists, settings, error handling,
unit tests, GitHub Actions build, Inno Setup installer script, portable and source packaging scripts, documentation.

## Verification actually performed (in the authoring environment: Linux, no Windows, no NuGet access)
| Check | Result |
|---|---|
| Core logic compiled and run with 65 unit-test cases (natural sort, episode parsing, subtitle finder, track cycling, hold-speed state, resume rules, shortcut map, display math, queue, folder scan) | **65 / 65 passed** (run through a small local runner on .NET 8, not through real xUnit) |
| Syntax check of all 38 C# files | clean |
| Type-check of Core + Data + Playback + all view-models/services against stand-in versions of the WPF, LibVLCSharp and SQLite APIs | **compiles, 0 errors** (this checks my code's internal consistency, NOT the real library APIs) |
| All XAML files are well-formed XML; every StaticResource/DynamicResource key exists; binding names match view-model members | passed |
| Data-layer tests (SQLite) | written, **not run** (needs the real SQLite package) |

## NOT verified (honest list)
* The real build: WPF/XAML compilation, and the exact LibVLCSharp / LibVLCSharp.WPF API surface (e.g. `VideoView`, `Media.Tracks`, `Equalizer`, `AudioOutputDevice`, `MediaPlayer.Size`) were written from knowledge of the libraries, not compiled against them. **Expect a few compile errors on the first GitHub build; they are usually one-line fixes.**
* NuGet versions are floating patch versions (`LibVLCSharp 3.9.*`, `VideoLAN.LibVLC.Windows 3.0.*`, `Microsoft.Data.Sqlite 10.0.*`, ...). The resolved versions are listed in the build logs (`packages.txt`).
* Everything at runtime: video rendering, the overlay-window ("airspace") approach, controls over video, fullscreen over the taskbar, hardware decoding, subtitles, audio tracks, speed, press-and-hold (mouse and touchpad), resume, installer behaviour, portable build start-up. See `docs/TESTING.md`.
* The installer and portable ZIP are produced only by the GitHub build; none exists yet.

## Design decisions worth knowing
* Playback surface: LibVLCSharp.WPF `VideoView` hosts all controls in its own transparent overlay window (the supported fix for WPF airspace). Controls therefore avoid ElementName bindings and use only application-level resources; clickable surfaces use alpha `#01000000` because fully transparent pixels are click-through.
* Glass: translucent gradient panels with hairline borders and soft shadows. True backdrop blur behind live video is not possible without experimental APIs, so it is intentionally not used.
* Subtitle appearance options are LibVLC start-up options, so the engine is rebuilt (video reopens at the same position) the next time the player opens after a change. Delay/track selection are live.
* Installer is per-user by default (no admin prompt, keeps the VLC plugin cache writable). `VANTA-Project.zip` contains source only; installer and portable ZIP are separate downloads (bundling them would triple the size and use up the free artifact storage).
* Single-file publishing is deliberately NOT used because LibVLC needs its `libvlc` folder next to the exe.

## Likely next actions
1. Run the GitHub build; send back the "Build errors" list from the run summary if it fails.
2. Fix compile errors, re-run until green.
3. Install, work through `docs/TESTING.md`, report problems.
4. Then: polish from real use (animation timing, flyout positions), performance tuning, optional code-signing.

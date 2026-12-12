# VANTA Player - user guide

## Opening videos
* **Open Video** (Ctrl+O) or **Open Folder** (Ctrl+Shift+O) on the home screen.
* Drag and drop files, folders or subtitle files onto the window.
* Opening one episode also lets you use Next / Previous for the other videos in that folder (can be switched off in Settings -> Playback).
* Opening a folder scans only that folder (and its subfolders if enabled), can be cancelled, and continues from the episode you watched last.

## Controls
Move the mouse to show the controls; they hide after about 2 seconds while playing.
* Click the picture: play / pause. Double-click: fullscreen.
* **Press and hold** the left mouse button (or press-and-hold the touchpad click) on the picture: temporary speed boost (default 1.5x). Release to return to normal speed.
* Mouse wheel: volume.
* Bottom bar: timeline, volume, previous / back 10 s / play / forward 10 s / next, subtitles, audio, speed, display mode, more, fullscreen.

## Keyboard shortcuts (defaults, changeable in Settings -> Keyboard)
| Key | Action |
|---|---|
| Space | Play / Pause |
| Left / Right | Seek 5 s |
| Shift + Left / Right | Seek 30 s |
| Up / Down | Volume |
| M | Mute |
| F / Esc | Fullscreen / exit |
| S / Shift+S | Next / previous subtitle track (cycles through Off) |
| Ctrl+Shift+S | Load subtitle file |
| A / Shift+A | Next / previous audio track |
| [ / ] / 0 | Slower / faster / reset speed |
| N / P | Next / previous video |
| . | Next frame |
| L | Loop |
| D | Cycle display mode (Fit, Fill/Crop, Stretch, Original) |
| Z / Shift+Z / Ctrl+0 | Zoom in / out / reset |
| G / H | Subtitle delay -/+ 50 ms |
| J / K | Audio delay -/+ 50 ms |
| I | Video info |
| F12 | Screenshot (saved to Pictures\VANTA Screenshots) |
| Ctrl+O / Ctrl+Shift+O / Ctrl+, | Open video / open folder / settings |

## Subtitles
* Embedded tracks are detected automatically. Files next to the video with the same name (`Movie.srt`, `Movie.en.ass`, ...) and files in a `Subs` folder are loaded automatically.
* Appearance (size, colour, outline, shadow, background, position) is in Settings -> Subtitles. Subtitle appearance changes are applied the next time a video is opened or when you return from Settings (the video restarts at the same position).
* ASS/SSA subtitles keep their own styling; the appearance options mainly affect plain-text subtitles (SRT, VTT).

## Your data
Library, history and settings are stored in `%LOCALAPPDATA%\VantaPlayer` (Settings -> Application -> Open data folder). Nothing is sent anywhere. Removing items or clearing history never deletes your video files.

## Known limitations
* Rare or damaged files, encrypted/DRM content, and some HDR/AV1 files may not play or may stutter; VANTA shows a plain message instead of technical errors.
* "Previous frame" stepping is not supported by the playback engine (next frame is).
* Glass panels are translucent rather than truly blurred: WPF cannot blur live video behind a panel without experimental Windows APIs, which this project avoids on purpose.
* Press-and-hold works with a mouse and with touchpads that report a normal button press when you click and hold. A touchpad "tap-and-hold" or palm-style gesture that Windows does not report as a mouse press cannot be detected.
* Rotation reloads the video at the current position.
* Several windows can be opened (each starts its own player); there is no single-instance mode.
* The installer is not code-signed, so Windows SmartScreen shows a warning the first time.

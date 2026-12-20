# Aven 4 user guide

Use the Home shortcut for a recent title. Under Playback, set the arrow and button interval, video previews, mini-player pinning and episode notice. Hover over a timeline for a timestamp and an approximate image. Use More → Mini-player to keep watching in a small window. Drag the top edge to move it. Restore or Escape returns to the original window.

The Subtitles menu also adjusts text position and outline. Size, position and outline changes briefly reload seekable video. Use a plain SRT for the most predictable result.

Select **Library** for history, Continue Watching, favorites and playlists. Select **Back to Home** to return.

## Opening videos and music
* **Open File** (Ctrl+O) or **Open Folder** (Ctrl+Shift+O) on the home screen. The file picker shows video and audio files.
* Drag and drop files, folders or subtitle files onto the window.
* Opening one file lets you use Next / Previous for the other files **of the same kind** in that folder: episodes for a video, tracks for a song (can be switched off in Settings -> Playback).
* Opening a folder scans only that folder (and its subfolders if enabled) for videos and audio, can be cancelled, and continues from the episode or track you played last.
* Links: sub-folders that are shortcuts/junctions/symbolic links are skipped when scanning (so a link can never lead the scan somewhere you did not choose). Pick the real folder instead.

## Audio files
MP3, FLAC, WAV, AAC, AC3/EAC3, DTS, OGG, OPUS, M4A and MKA play on their own with a dedicated audio screen (no picture is created). Previous/Next, resume position, history, favourites and playlists work as for videos. Video-only features (subtitles, display modes, zoom, rotation, screenshot, frame step, video info) are hidden or politely refused for audio. "Load audio file..." in the Audio menu is separate: it adds an extra audio **track to a playing video**.

## Subtitle size

Open Subtitles and choose −, + or Reset. Changes are grouped before a brief reload. Use Subtitle appearance for advanced options. Image subtitles and author-styled tracks may not respond. Check the active track if a file contains multiple external tracks.

## Controls
Move near the bottom in fullscreen or press Tab to reveal controls. Enable movement anywhere in Playback settings if preferred. In the window, move the mouse to show controls; they hide after about 2 seconds while playing.
* Click the picture: play / pause. Double-click: fullscreen.
* **Press and hold** the left mouse button (or press-and-hold the touchpad click) on the picture: temporary speed boost (default 2×). Release to restore the previous speed. Hidden controls stay hidden while holding.
* Click anywhere along the seek bar, or drag to preview the time and release to seek. The player stays paused if it was paused. A lost capture cancels the preview.
* Mouse wheel: volume.
* In fullscreen the bottom row contains play, volume, time, the timeline, subtitles, audio, More and the exit button. Press Right twice for a brief +10s indicator with the default interval.
* Windowed controls include the following items — timeline, volume, previous / back 10 s / play / forward 10 s / next, subtitles, audio, speed, display mode, more, fullscreen.

## Keyboard shortcuts (defaults, changeable in Settings -> Keyboard)
| Key | Action |
|---|---|
| Space | Play / Pause |
| Left / Right | Seek one interval (5 s by default) |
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
* Open Subtitles while watching to pick a language, change delay or adjust text size. Use minus or plus for 25 percentage points, or reset to 100%. Pause briefly after the last click while the video reloads. On non-seekable media, the choice applies to a later video. If the current line disappears, seek briefly to refresh it. Image subtitles have fixed lettering.
* Embedded tracks are detected automatically. Files next to the video with the same name (`Movie.srt`, `Movie.en.ass`, ...) and files in a `Subs` folder are loaded automatically.
* Appearance (size, colour, outline, shadow, background, position) is in Settings -> Subtitles. Subtitle appearance changes are applied the next time a video is opened or when you return from Settings (the video restarts at the same position).
* ASS/SSA subtitles keep their own styling; the appearance options mainly affect plain-text subtitles (SRT, VTT).

## Large libraries
The library list loads 120 entries at a time; press **Show more** to load the next page. Search, sort and favourites cover the whole library, not just what is shown.

## Your data
Library, history and settings are stored in `%LOCALAPPDATA%\VantaPlayer` (Settings -> Application -> Open data folder). Nothing is sent anywhere. Removing items or clearing history never deletes your video files.

## Known limitations
* Rare or damaged files, encrypted/DRM content, and some HDR/AV1 files may not play or may stutter; Aven shows a plain message instead of technical errors.
* "Previous frame" stepping is not supported by the playback engine (next frame is).
* Glass panels are translucent rather than truly blurred: WPF cannot blur live video behind a panel without experimental Windows APIs, which this project avoids on purpose.
* Press-and-hold works with a mouse and with touchpads that report a normal button press when you click and hold. A touchpad "tap-and-hold" or palm-style gesture that Windows does not report as a mouse press cannot be detected.
* Rotation reloads the video at the current position.
* Display rules: aspect-ratio and crop presets exist only in Fit mode and cancel each other; choosing another display mode clears them; zoom is unavailable while stretched.
* If the library file is damaged, Aven sets it aside as `vanta.db.corrupt-<time>` (never deletes it) and starts a fresh one. If it is merely locked, read-only or from a newer VANTA, Aven runs without saving and tells you so; your file is left untouched.
* Several windows can be opened (each starts its own player); there is no single-instance mode.
* The installer is not code-signed, so Windows SmartScreen shows a warning the first time.

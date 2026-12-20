# Version 4

Use a disposable hosted Windows runner. The smoke build drives mouse events through Settings and the timeline. It checks subtitle sizing, mini-player, thumbnails and keyboard input. Verify pictures in the build logs. On physical machines also try high DPI, pointer loss, seeking while decoding high bit-rate media, caption reloads during a file change and shutdown with a pending seek. Previous checklists below describe earlier versions.

# 3.0 fullscreen regression

Play tests/Media/Orbit.mp4, enter fullscreen, wait for the row to disappear, and press Right twice and Left once. Check time and compact feedback without waking the row. Hold and release at 1.25×. Move to the edge and drag to 10%, 50% and 90%. Repeat with a paused video, track changes, Alt+Tab, and a size reload. Confirm actual text output using an SRT. Test bright and dark content at 100–200% scaling and across monitors.

CI compiles tests/WindowsPlayback.cs only after packaging. It sends WPF arrow events and calls the hold and timeline logic directly. It does not drive a physical mouse or confirm rendered glyphs.

# Windows 2.0 interaction checks

Use a local seekable clip with a known duration. Click at 10%, 50% and 90%, then drag backward. Compare native time with the target and check that no pending preview survives focus loss. Repeat paused and fullscreen, with subtitles and alternate audio enabled. At 1.25x let controls fade and hold the picture for 220 ms. Only the speed indicator should appear. Release outside, switch focus and change media. Verify 1.25x returns and that dragging the timeline never triggers a hold. Repeat on a touchpad and mixed-DPI monitors. These are manual checks, not recorded passes.

# Testing checklist for your laptop

The automated checks above cover a short generated clip. Use this additional checklist for physical devices and a wider range of media.
Please tick what works and tell me what doesn't (a short note like "subtitles from the S key do nothing" is perfect).

Status key: `[ ]` not yet tested by anyone, `[x]` works, `[!]` problem.

## Install / launch
- [ ] VANTA-Setup.exe installs (SmartScreen warning is expected: click More info -> Run anyway)
- [ ] Start Menu and desktop shortcut start the app
- [ ] The home screen looks right (black background, glass cards, no text cut off)
- [ ] VANTA-Portable.zip: extract, run VantaPlayer.exe
- [ ] Uninstall works; reinstall works; your history is still there afterwards

## Playback (use your own files)
- [ ] MP4, MKV, AVI, MOV open and play (picture AND sound)
- [ ] Play/pause, seek by clicking the timeline, seek with arrow keys
- [ ] Volume (slider, Up/Down, mouse wheel), mute (M)
- [ ] Controls appear on mouse move and hide after ~2 s while playing
- [ ] The bottom bar and menus are clickable while a video plays (this is the "airspace" check: controls over video)
- [ ] Window resize, maximize, snap (drag to screen edge) while a video plays
- [ ] Fullscreen (F, double-click, Esc) covers the taskbar; controls still work; exiting returns to the same size
- [ ] Windows display scaling at 125%/150%: nothing is blurry or mis-sized
- [ ] Opening a missing/damaged file shows a friendly message and the app stays usable

## Speed
- [ ] Speed menu presets work; [ and ] change speed; 0 resets; audio pitch stays natural
- [ ] **Press and hold** the mouse on the picture: after ~0.2 s it shows 2×; release returns to normal
- [ ] Same with a laptop touchpad (click and hold the pad)
- [ ] Alt+Tab away while holding: speed returns to normal
- [ ] Switching video / pausing while holding: never stuck fast
- [ ] A normal quick click still just pauses/plays

## Subtitles
- [ ] A same-name `.srt` next to the video loads automatically
- [ ] `.ass` styling looks right
- [ ] **S** cycles English -> next -> Off -> first, with a small notice; Shift+S goes backwards
- [ ] Embedded subtitle tracks (MKV) are listed with readable names
- [ ] Ctrl+Shift+S loads a file; dragging a subtitle file onto the player works
- [ ] G / H shift subtitle timing
- [ ] Settings -> Subtitles: size/colour/outline changes apply (after reopening the video)

## Audio
- [ ] A / Shift+A switch audio tracks (multi-audio MKV)
- [ ] Audio delay J / K
- [ ] Audio device and equalizer choices in Settings

## Display
- [ ] Fit, Fill/Crop, Stretch, Original size each look correct (also in fullscreen)
- [ ] Zoom, aspect ratio and crop presets, rotation

## Audio-only files
- [ ] An MP3 and a FLAC open from the file picker and by drag and drop; the audio screen shows (no black window)
- [ ] Play/pause, seek, volume, speed, Next/Previous track (and auto-play next) work
- [ ] Opening a folder of music queues the tracks in order; resume remembers the position
- [ ] Subtitle / display / rotation controls are hidden or refused for audio
- [ ] "Load audio file..." on a playing video still adds an extra track to that video

## Switching quickly
- [ ] Open a video, press Back, immediately open another: it plays (no stuck/black picture, no random stop)
- [ ] Open a missing file (move one after it appears in Recent): a clear message, and the previous video stops
- [ ] Switch between 5-10 videos rapidly with N/P: always ends on the last one

## Subtitle / audio loading messages
- [ ] Loading a valid .srt says "Subtitle loaded"; loading a broken or non-subtitle file says it could not be loaded (never "loaded")

## Fullscreen on several monitors
- [ ] Fullscreen on the second monitor (also if it is left of / above the main one) fills exactly that monitor; Esc returns to the same place and size

## Library
- [ ] Recently Played and Continue Watching fill in; resume position is restored
- [ ] Open Folder: episodes sort 1, 2, 3 ... 10; Next episode / auto-play next
- [ ] Favourites, playlists (right-click a card), search, sort
- [ ] With a very large library, "Show more" reveals the rest
- [ ] Existing history from the previous version is still there after updating
- [ ] Remove from VANTA and Clear history never delete the video files
- [ ] Restart the app: history and settings are still there

## Performance (i5-12450H / RTX 3050 laptop)
- [ ] 1080p H.264 and HEVC play smoothly; 4K SDR if you have one
- [ ] Settings -> Video decoding: Automatic vs Software; note CPU usage in Task Manager
- [ ] No growing memory use after opening 10 videos in a row

I'll fix whatever you find. Logs (useful for me): Settings -> Application -> Open logs.

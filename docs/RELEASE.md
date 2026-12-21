# Aven Video Player 5.0 RC2 for Windows x64

Close the previous player and run the **Setup.exe** in this release. Keep the existing installation folder. You can also extract the entire **Portable.zip** to a new folder and run **VantaPlayer.exe**. Both packages include .NET and VLC. Both use your existing local settings and library. The installer is unsigned.

## RC2 correction

Choose this build over RC1. A damaged MP4 could appear to finish immediately, mark the item as watched or skip to another video. The player now reports a playback error and lets you select another file.

## What changed

- Videos open maximized from Home. Double-click to switch to fullscreen and back.
- Moving the pointer anywhere reveals fullscreen controls. They hide after about two seconds of inactivity. On upgrade this preference switches on once. If you prefer the bottom edge only, turn it off in Playback.
- Continue Watching shows progress and time, handles long names and flags missing files.
- Temporary 2× playback restores your prior speed. Timeline images reuse a stopped decoder during scrubbing and release it after inactivity.
- Settings writes run in order off the interface thread. Text subtitle changes hold the previous picture during a brief renderer reload.
- The player, shortcuts and installer use the new monochrome Aven Video Player identity.

## Why this is a candidate

Text styling still takes about a second on the test clips. Styled or image subtitles may ignore these changes. Preview images depend on the source. Short tests showed faster uncached previews, similar memory and no consistent CPU savings. One 4K sample in a diagnostic switching test showed no displayed frame. Longer viewing, audio sync, hardware-specific speed recovery, mixed display scaling and Windows 10 still need validation.

See the [validation record](https://github.com/praxavvv-eng/vanta-player/blob/dev/aven-5/DEVELOPMENT_STATUS.md) and [screenshots](https://github.com/praxavvv-eng/vanta-player/tree/dev/aven-5/docs/screenshots). This is a personal-use prerelease.

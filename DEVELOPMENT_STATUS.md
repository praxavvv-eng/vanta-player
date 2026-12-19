# 3.0 evaluation notes

RC2 local integration on Windows 11 x64 used a generated 30-second movie. Paused seek readbacks were 3000, 15000, 27000 and 6000 ms. A subtitle reload retained 6000 ms, pause and track IDs 1 and 4. WPF Right twice showed +10s and Left moved back while opacity stayed zero. Temporary rate was 2 and returned to 1.25. Tests invoked hold and scrub logic directly. Native time was sampled 300 ms after each request. This is a readback check, not a measurement of the first visible frame. The warm RC2 probe logged 287 ms from loading LibVLC to the engine ready event.

The first observed engine initialization took 17 seconds and a later warm one took 0.48 seconds, from local logs. This comparison measures cache state, not a version improvement. Standalone Direct3D thumbnail warnings in earlier testing were not seen in the WPF app log. Cause remains unconfirmed. No universal GPU, memory or dropped-frame claims.

[Tagged RC2 Windows run](https://github.com/praxavvv-eng/vanta-player/actions/runs/50482885846) passed 177 tests and the playback check. Compare the [initial SRT](docs/screenshots/Fullscreen.png) with the [larger SRT after seeking](docs/screenshots/Jump.png). The line was absent just after reloading while paused and at the first sample after resuming. It was visible at the new size after the next seek. Image and styled subtitles may ignore this setting.

Remaining checks include physical dragging, touchpad holds, mixed DPI, multi-monitor fullscreen, long sessions and upgrades over existing data. See the Actions results for the exact release commit. The default branch is separate until approved.

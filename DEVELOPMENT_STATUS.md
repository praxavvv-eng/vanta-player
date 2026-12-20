# Aven 4 evaluation

The [first Windows run](https://github.com/praxavvv-eng/vanta-player/actions/runs/50612987770) passed 182 automated tests and verified installation over RC2, installed and portable startup, removal, all six settings categories with mouse input, persistence readback, native click and drag, thumbnail creation, mini-player restore, fullscreen shortcuts, caption refresh and speed restoration. Playback was observed at 812 ms from open with 400 ms polling and a 238 MiB working set. This is a single runner observation after engine initialization.

An isolated Windows 11 probe reproduced V3 leaving Audio, Appearance and Playback visible simultaneously. Aven showed only the requested page. A generated dual-audio MKV test selected audio 2 and subtitle 3, retained both at 12400 ms paused across three quick style requests and returned from Settings paused. The next process read a 17-second seek interval and resumed near the saved position. A first local native initialization took 22.7 seconds. No comparative performance claim.

Aven is provisional. An [Android browser](https://play.google.com/store/apps/details?id=dev.furina.aven) advertises a built-in aven player. The repository, executable, installer identity and profile location remain unchanged. Further name and plugin licensing review is pending.

Untested areas include long 4K sessions, Windows 10, real touchpads, mixed DPI, HDR, GPU load, dropped frames and AV sync. Size controls depend on the text renderer. Styling briefly interrupts decoding.

# 3.0 evaluation notes

RC2 local integration on Windows 11 x64 used a generated 30-second movie. Paused seek readbacks were 3000, 15000, 27000 and 6000 ms. A subtitle reload retained 6000 ms, pause and track IDs 1 and 4. WPF Right twice showed +10s and Left moved back while opacity stayed zero. Temporary rate was 2 and returned to 1.25. Tests invoked hold and scrub logic directly. Native time was sampled 300 ms after each request. This is a readback check, not a measurement of the first visible frame. The warm RC2 probe logged 287 ms from loading LibVLC to the engine ready event.

The first observed engine initialization took 17 seconds and a later warm one took 0.48 seconds, from local logs. This comparison measures cache state, not a version improvement. Standalone Direct3D thumbnail warnings in earlier testing were not seen in the WPF app log. Cause remains unconfirmed. No universal GPU, memory or dropped-frame claims.

[Tagged RC2 Windows run](https://github.com/praxavvv-eng/vanta-player/actions/runs/50482885846) passed 177 tests and the playback check. Compare the [initial SRT](docs/screenshots/Fullscreen.png) with the [larger SRT after seeking](docs/screenshots/Jump.png). The line was absent just after reloading while paused and at the first sample after resuming. It was visible at the new size after the next seek. Image and styled subtitles may ignore this setting.

Remaining checks include physical dragging, touchpad holds, mixed DPI, multi-monitor fullscreen, long sessions and upgrades over existing data. See the Actions results for the exact release commit. The default branch is separate until approved.

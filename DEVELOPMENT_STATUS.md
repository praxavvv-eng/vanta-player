# 3.0 evaluation notes

Windows x64 local integration used a generated 30-second movie. Paused seek readbacks were 3000, 15000, 27000 and 6000 ms. A subtitle reload retained 6000 ms, pause and track IDs 1 and 4. WPF Right twice showed +10s and Left moved back while opacity stayed zero. Temporary rate was 2 and returned to 1.25. Tests invoked hold and scrub logic directly.

The first observed engine initialization took 17 seconds and a later warm one took 0.48 seconds, from local logs. This comparison measures cache state, not a version improvement. Standalone Direct3D thumbnail warnings in earlier testing were not seen in the WPF app log. Cause remains unconfirmed. No universal GPU, memory or dropped-frame claims.

Remaining checks include physical dragging, touchpad holds, mixed DPI, multi-monitor fullscreen, actual subtitle glyph changes, long sessions and upgrades over existing data. See the Actions results for the exact release commit. The default branch is separate until approved.

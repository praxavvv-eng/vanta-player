# Windows release candidate
Based on main aafeffe. SDK 10.0.400. Pinned and locked packages including LibVLCSharp 3.9.7.1 and VLC 3.0.24.
Release compiled on Windows. 157 tests passed. Native smoke with generated H.264 MKV and WAV passed for playback, two audio tracks, two subtitle tracks, seek, pause, resume and 1.25x to 2x to 1.25x rate readback. Direct3D logged thumbnail clip warnings.
Build outputs go to artifacts/. Unsigned. Pending full interactive gesture, accessibility, multiple monitors, hardware, format matrix and upgrade verification. No performance or complete feature coverage claimed.
Local Windows launch, VLC initialization and clean shutdown passed. CI https://github.com/praxavvv-eng/vanta-player/actions/runs/50328526288 passed including packaging and 323 x64 plugin files.

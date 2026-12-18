# Windows 2.0 preview

Based on dev/vanta-release at f9d329c. Windows Release and 165 tests passed during development. Native tests used generated MP4, MKV, MOV, WebM and WAV. For each video, 30 queued seeks followed by four timed seeks and 20 speed cycles passed. Two audio tracks and two subtitle tracks were selected. Direct3D logged thumbnail clip warnings in the standalone engine test.

An isolated WPF integration build exercised the real player view model. Paused targets of 1802, 9012, 16221 and 3605 ms matched LibVLC exactly. Fullscreen retained pause. A 2x boost kept control opacity at zero and restored 1.25x. WPF captures exclude native video. Physical mouse, touchpad, long sessions, mixed DPI and upgrades over existing libraries remain manual checks. No comparative CPU, GPU or memory benchmarks. See tagged GitHub Actions for final packaging results. Unsigned.

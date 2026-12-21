# Aven Video Player 5.0 RC2 validation

This is a personal-use Windows x64 candidate. Development started from 6f37b15 on both main and dev/aven-4. The V4 installer was built from 7d86c46. The [previous release](https://github.com/praxavvv-eng/vanta-player/releases/tag/v4.0.0-rc.1) remains available.

## Local Windows playback comparison

Two runs per version, each with two alternating passes through generated 22-second H.264 MP4 clips at 24 fps, using the same machine, automatic decoding and normal window size. Each CPU sample covers 5.5 seconds of playback and is normalized to logical processor count. This compares the V4 source with V5 stabilization builds before the final Home styling changes. See [method and harness](docs/TESTING.md).

| Measurement | V4 | V5 |
| --- | ---: | ---: |
| Uncached 1080p preview, median of 12 | 339.3 ms | 175.0 ms |
| Cached preview, 4 hits | <0.1 ms | <0.1 ms |
| Mean CPU at 1080p, 4 samples | 3.14% | 3.74% |
| Mean CPU at 4K, 4 samples | 1.26% | 2.00% |
| 1080p working set / private, MiB | 620–629 / 537–550 | 599–620 / 522–542 |
| 4K working set / private, MiB | 1041–1058 / 966–980 | 1014–1055 / 938–980 |
| After stopping via unavailable item, MiB | 394–404 / 296–300 | 392–402 / 294–305 |
| Native 2× to 1× acknowledgement, median of 24 | 0.2 ms | 0.2 ms |
| Next clock change after release, median | 146.5 ms | 149 ms |
| First observed engine initialization on rebuild | 22.53 s | 22.59 s |

Uncached previews were 48% faster by median. CPU use was higher in these short samples, particularly at 4K. Memory ranges overlapped and no sustained leak test was performed. Startup varies with caches. Another V5 launch observed the engine at 2.76 seconds. These times include instrumentation and initialization. The native clock and rate acknowledgement alone cannot establish when a new picture appeared or whether audio remained synchronized.

Raw runs for [V4](docs/validation/v4-comparison.txt), [V4 repeat](docs/validation/v4-repeat.txt), [V5](docs/validation/v5-comparison.txt) and [V5 repeat](docs/validation/v5-repeat.txt).

## Windows checks

[Windows integration run](https://github.com/praxavvv-eng/vanta-player/actions/runs/50728678115) used a generated 30-second movie and real pointer input. An early single-pixel startup probe could mistake the loading screen for video and was discarded. The revised test detected distinct colors on two parts of the video at 750 ms. The video occupied the exact 1024 × 720 work area. The installed file command opened a maximized window with a path containing spaces. All six reveal probes reached at least 90% opacity in 10–44 ms on the hosted desktop. A real 2× hold restored 1.25× in 1.0 ms and a sampled pixel changed within 50 ms. Across runs, pixel change took as long as 341 ms. This runner can have Windows animations disabled. Eight category switches verified the selected and visible page. Their input cycles include deliberate pointer delays and cannot measure pure rendering latency.

Paused and playing text refresh took 910 and 974 ms with no blank center sample in 44 observations. Shorter flashes between samples remain possible. Separate local tests with dual-audio MKV, HEVC, embedded tracks and external SRT preserved the selected track IDs and paused position at six seconds. After serializing frame capture with player teardown, the four local refreshes took 864–1002 ms. [Local results](docs/validation/captions.txt) record the last toast text even after it has faded. Active preview checks use actual pointer movement over the rail after changing text size.

The Windows job builds the production installer and portable archive before compiling the integration harness. It validates clean installation, V4 upgrade, shortcut target, executable metadata, icon presence, Open With registration, bundled files, launch and uninstall. The V4 upgrade test uses a disposable account. Back up valuable local data before testing a candidate.

## Switching, resume and seeking

A maximized [16-open sequence](docs/validation/switches.txt) alternated 1080p, 4K, HEVC and dual-audio MKV. Working set for the fourth clip went from 580 to 600 MiB over four passes. Peak sampled working set was 1258 MiB and peak private memory was 1507 MiB. After a restart, 8003 ms resumed at 8044 ms and both custom settings persisted. Production disables decoder statistics. Those zero counters are unavailable data.

In a separate [32-open diagnostic run](docs/validation/diagnostic.txt) with VLC statistics enabled, one 4K sample showed no displayed frames and a zero clock. Subsequent opens worked. The counters recorded no lost pictures, which cannot rule out stalls. A [two-hour generated timeline](docs/validation/long-seeks.txt) made from a loop of Orbit confirmed the last target of six rapid three-seek groups, including the final seconds. It was only played for short intervals.

[Windows interaction log](docs/validation/windows-v5.txt)

A [32-open repeat](docs/validation/repeat-switches.txt) measured both ends of each clock interval. All advanced by at least 1996 ms and VLC reported 1933 displayed pictures in total. The earlier stall did not recur. [Additional rate trials](docs/validation/decode-modes.txt) covered software, D3D11 preference and automatic decoding. All 12 restored 1.25× after 2× within 2 ms by the native rate readback. A decoder preference does not prove which device handled every frame. These early V5 runs preceded the RC2 end-of-media correction.

A thin light strip was visible at the top of two fullscreen subtitle captures in one hosted run. Other runs including the RC1 tag showed black letterboxing in that region. The cause is unconfirmed. A center-pixel probe cannot exclude edge artifacts.

## RC2 recovery

Local [error recovery results](docs/validation/recovery.txt) cover a mislabeled text file, an empty file and a truncated MP4. All three now show an error without remaining busy. Opening a valid video afterward succeeded in every case.

## Remaining checks

Two-hour viewing and memory growth, GPU utilization, dropped frames, sustained A/V sync, sleep/wake, Alt+Tab and touchpad combinations, Windows 10, mixed DPI and multiple displays, real personal libraries and all styled or bitmap subtitle formats still require coverage. No claim of universal flash-free playback or lower power use is made. See the [physical PC checklist](docs/TESTING.md).

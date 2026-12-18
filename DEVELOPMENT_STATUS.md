# Development status - VANTA Player 1.0.0 (release-hardening pass)

This pass was made on a local copy of the project (the version delivered earlier). The GitHub repository itself could
not be reached from the authoring environment, so nothing here has been committed, pushed or run on GitHub Actions yet.

## Changes in this pass
**Build and release pipeline**
* Fixed the PowerShell parse error (`"$f: MISSING"` -> `"${f}: MISSING"`; the old script is reproduced and fixed with a real PowerShell parser).
* New `scripts/validate-scripts.ps1` (parses every script) and `scripts/test-helpers.ps1` (self-test of ZIP/test-result/log helpers); both run first in CI.
* `build-windows.ps1` rewritten: `$ErrorActionPreference = 'Stop'`, every native tool's exit code checked, stderr text not treated as failure,
  **failed/missing/zero tests fail the build**, no packaging when tests fail, outputs removed on failure, outputs verified (exists, non-empty,
  valid ZIPs with required entries, 100+ VLC plugin files, MZ header on the installer), stage-by-stage result table in the run summary.
* Workflow: artifact retention 14 days; logs always uploaded; generated NuGet lock files offered as a download.
* NuGet auditing re-enabled; HIGH/CRITICAL vulnerability warnings (NU1903/NU1904) fail the build; lock files supported (`--locked-mode` once committed).
* `TreatWarningsAsErrors` for `VantaPlayer.Core` (verified warning-free). Other projects report distinct warnings in the run summary for review.

**Playback engine**
* All blocking native operations (open, stop, pause/resume, seek, rate, add track, teardown) run on one ordered queue (`PlayerCommandQueue`);
  an old Stop can never run after a newer Open; operations queued for a replaced player are dropped; an old player is destroyed only after its pending work.
* Event handlers are removed when a player is replaced and ignored if they come from a non-current player.
* `LoadCurrentAsync` invalidates older loads first; a missing file stops the previous playback and shows an error; leaving to Home cancels a load in flight.

**Data safety**
* Only a positively identified corrupt database is set aside (renamed with its -wal/-shm files, never deleted, partial moves undone).
  Locked, read-only, disk, newer-version and failed-migration cases leave the file untouched and run from memory with a clear warning.
* Versioned, transactional migrations (schema v2 adds `media_kind`), automatic pre-upgrade backup (last 3 kept), newer-version files are never modified.

**Features and fixes**
* Standalone audio playback end to end (picker, drag and drop, folder scan, queues, library/history/resume, audio screen, video-only controls hidden/guarded).
* External subtitle/audio loading reports the real result; automatic subtitle loading logs failures and tells the user if none could be used.
* Library paging ("Show more"), natural sort across pages, accurate counts.
* Folder scanner skips link/junction sub-folders, prevents loops and duplicates.
* One `DisplayState` defines Fit/Fill/Stretch/Original, aspect, crop, zoom and rotation without conflicts.
* Installer: video and audio file associations (separate optional tasks) generated from the supported lists and enforced by a test; per-user install; user data never removed.
* Fullscreen sizes the window to the current monitor rectangle with `SetWindowPos` (handles negative coordinates and mixed DPI).

## Verification actually performed (authoring environment: Linux, no Windows, no NuGet access)
| Check | Result |
|---|---|
| Core logic + new Core tests, compiled and run through a small local runner on .NET 8 (130 cases, repeated 5 times) | **130 / 130 passed every run** |
| Core project compiled with warnings treated as errors | clean |
| Syntax check of all 44 C# files | clean |
| Type-check of Core + Data + Playback + all view-models and services against stand-ins for the WPF, LibVLCSharp and SQLite APIs | **0 errors, 0 warnings in project code** (checks internal consistency, not the real library APIs) |
| All XAML files well-formed | passed |
| PowerShell: all 4 scripts parsed with real PowerShell 7.4; the original `scripts/build-windows.ps1:232` error was reproduced before the fix | passed |
| PowerShell helper self-test (ZIP checks, result parsing, error extraction) executed | passed |
| `build-windows.ps1` control flow run against a fake `dotnet`: failing tests, no test results, zero tests -> build fails, no outputs; passing tests but empty bundle -> fails at the native-files check | behaved as required in all 4 scenarios |

## NOT verified (honest list)
* **Nothing was run on Windows.** No real restore/build, no real xUnit run, no installer build, no GitHub Actions run, no playback of any file.
* The **database tests** (migration, recovery, locking, paging, audio kind) are written but have never executed: the SQLite package is unavailable here.
  Their expectations (for example that a trigger-induced migration failure leaves the file at version 1) are untested assumptions about SQLite behaviour.
* The real LibVLCSharp / LibVLCSharp.WPF API surface was written from knowledge, not compiled against (`VideoView`, `Media.Tracks`, `Equalizer`, `AudioOutputDevice`, `AddSlave`, `:no-video`).
  Expect a few first-build compile errors.
* Package versions are still patch-level floating; they can only be pinned from a real restore (lock-file mechanism is in place).
* Runtime behaviour: overlay controls over video, hold-to-speed, fullscreen on several monitors, audio-only screen, hardware decoding, subtitles, installer and portable start-up.
* No unit tests exist for `PlayerViewModel` itself (it depends on WPF and LibVLC); its load/stop sequencing relies on the tested `LoadSequencer`, `PlayerCommandQueue` and `DisplayState` building blocks.
* Compiler warnings of the App/Data/Playback/Tests projects are not yet treated as errors (they could not be enumerated without a real compile); the run summary lists them.

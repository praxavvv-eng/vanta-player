# VANTA Player

A premium, matte dark video **and audio** player for Windows 10/11 (x64). Built with C# / .NET 10, WPF and LibVLC.
Local-only: no account, no cloud, no analytics.

**Status:** 2.0.0 preview for Windows x64. See `DEVELOPMENT_STATUS.md` for exactly what has and has not been verified.

Home opens files directly. Library keeps recent media, favorites and playlists together. Drag the timeline to preview time and release to seek. Holding the video temporarily changes speed without waking hidden controls.

## What a build produces
| File | What it is |
|---|---|
| `VANTA-Setup.exe` | Installer (per-user by default, no admin prompt) |
| `VANTA-Portable.zip` | Extract and run, no installation |
| `VANTA-Project.zip` | Clean source code |

These are only produced when restore, build **and all unit tests** succeed and the outputs pass verification.

## How to build
Easiest: let GitHub build it for you. Follow **`docs/GITHUB-SETUP.md`** (no terminal needed).
Alternative (Windows PC with the .NET 10 SDK and Inno Setup 6): `pwsh ./scripts/build-windows.ps1`

## Using it
See `docs/USER-GUIDE.md` (features, shortcuts, limitations) and `docs/TESTING.md` (what to check on your PC).

## Project layout
```
src/VantaPlayer.Core       models, rules, shortcut map, display state, scanning, queues (no UI, unit-tested)
src/VantaPlayer.Data       SQLite storage: versioned migrations, safe recovery, paging
src/VantaPlayer.Playback   LibVLC engine wrapper with an ordered playback command queue
src/VantaPlayer.App        WPF app: views, view-models, theme
tests/VantaPlayer.Tests    unit tests (logic, database, installer/extension sync)
installer/                 Inno Setup script
scripts/                   build-windows.ps1, validate-scripts.ps1, test-helpers.ps1
.github/workflows/         build-windows.yml (GitHub Actions)
```

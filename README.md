# VANTA Player

## [3.0 Immersive Edition · Release candidate 2](https://github.com/praxavvv-eng/vanta-player/releases/tag/v3.0.0-rc.2)

[Windows x64 installer](https://github.com/praxavvv-eng/vanta-player/releases/download/v3.0.0-rc.2/VANTA-3.0.0-rc.2-Windows-x64-Setup.exe) · [Portable ZIP](https://github.com/praxavvv-eng/vanta-player/releases/download/v3.0.0-rc.2/VANTA-3.0.0-rc.2-Windows-x64-Portable.zip) · [Source](https://github.com/praxavvv-eng/vanta-player/releases/download/v3.0.0-rc.2/VANTA-3.0.0-rc.2-Source.zip) · [SHA-256](https://github.com/praxavvv-eng/vanta-player/releases/download/v3.0.0-rc.2/SHA256SUMS.txt)

[Windows build and tests](https://github.com/praxavvv-eng/vanta-player/actions/runs/50482885846) · [All versions](https://github.com/praxavvv-eng/vanta-player/releases)

The unsigned preview includes VLC and .NET. Run Setup or extract the entire portable ZIP. The [3.0 branch](https://github.com/praxavvv-eng/vanta-player/tree/dev/vanta-3.0-immersive) contains the new interface, screenshots and guide. The code on main still targets 1.0.

## Version 1.0 on this branch

A premium, AMOLED-black video **and audio** player for Windows 10/11 (x64). Built with C# / .NET 10, WPF and LibVLC.
Local-only: no account, no cloud, no analytics.

**Status:** version 1.0.0, release-hardening pass. See `DEVELOPMENT_STATUS.md` for exactly what has and has not been verified.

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

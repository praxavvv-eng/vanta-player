# Immersive Edition

Build from dev/vanta-3.0-immersive. Use dotnet restore --locked-mode followed by pwsh ./scripts/build-windows.ps1 on Windows with Inno Setup 6. CI adds a separate VantaSmoke build to exercise the real WPF overlay and native engine after the clean packaging step. Only tagged builds publish version-specific assets and recomputed hashes. Keep the release job scoped to contents write. Check docs/RELEASE.md before tagging.

# Windows builds

Push a dev/ branch or open a pull request. The Windows workflow selects .NET 10 using global.json, restores locked packages, runs tests and packages x64 with Inno Setup 6. It installs and launches in an isolated runner and checks the extracted portable copy. Download the four artifacts from the successful run. Candidate tags such as v3.0.0-rc.1 create GitHub prereleases. Stable publication requires owner approval.

For a local Windows build install the .NET 10.0.405 SDK listed in global.json and Inno Setup 6 and run pwsh ./scripts/build-windows.ps1. Set VANTA_ISCC to the full compiler path for custom installations. Outputs are under artifacts. SHA256SUMS.txt is produced by CI.

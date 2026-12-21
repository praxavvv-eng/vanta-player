# Building Aven Video Player on Windows

Install .NET SDK 10.0.405 x64, PowerShell 7 and Inno Setup 6. Use the repository root for all commands.

```powershell
dotnet restore --locked-mode
dotnet test -c Release --no-restore
pwsh ./scripts/build-windows.ps1
```

For a custom compiler location, set VANTA_ISCC to the full path to ISCC.exe. The local output directory is artifacts. Internal package filenames and VantaPlayer.exe retain their legacy names. GitHub assigns Aven Video Player release filenames and recomputes SHA-256 hashes at publication.

Branch and pull request builds run Windows tests. Only a version tag can run the publishing job. Check the release notes and validation record before tagging. Keep previews marked as prereleases until stable acceptance is complete. The test-only VantaSmoke property belongs on the disposable hosted runner.

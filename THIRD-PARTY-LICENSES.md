# Third-party components

VANTA Player is built on open-source software. This file lists what is bundled and under which license.
The full license texts are published by each project (links below). Please keep this file with the app.

| Component | Purpose | License | Project |
|---|---|---|---|
| LibVLC (VLC media player engine, native Windows build) | Video and audio decoding and playback | LGPL-2.1-or-later (see note) | https://www.videolan.org/vlc/ |
| VideoLAN.LibVLC.Windows (NuGet package) | Packaged native LibVLC binaries and plugins | LGPL-2.1-or-later per package metadata (see note) | https://www.nuget.org/packages/VideoLAN.LibVLC.Windows |
| LibVLCSharp and LibVLCSharp.WPF | .NET bindings and WPF video surface for LibVLC | LGPL-2.1 | https://github.com/videolan/libvlcsharp |
| .NET runtime and WPF (self-contained) | Application runtime | MIT | https://github.com/dotnet/runtime , https://github.com/dotnet/wpf |
| Microsoft.Data.Sqlite | SQLite access | MIT | https://github.com/dotnet/efcore |
| SQLitePCLRaw (bundle_e_sqlite3) | SQLite native library loader | Apache-2.0 | https://github.com/ericsink/SQLitePCL.raw |
| SQLite | Embedded database engine | Public domain | https://www.sqlite.org/copyright.html |
| Microsoft.Extensions.DependencyInjection | Dependency injection | MIT | https://github.com/dotnet/runtime |
| xUnit (tests only, not shipped) | Unit tests | Apache-2.0 | https://xunit.net |
| Inno Setup (build tool only, not shipped) | Installer creation | Inno Setup License | https://jrsoftware.org/isinfo.php |

## Notes

* VANTA Player is an independent project. It is **not** made, endorsed or supported by VideoLAN. "VLC" and the
  VLC cone are trademarks of VideoLAN; VANTA Player does not use them.
* LibVLC is licensed under the LGPL, which allows it to be used by an application that is itself not open-source,
  provided the LGPL library stays replaceable. VANTA keeps LibVLC as separate, unmodified DLL files in the
  `libvlc` folder next to the program, so it can be replaced.
* The official VLC Windows build contains many plugin modules. Most are LGPL; some modules in VLC's full
  distribution can be GPL-licensed. **This project has not audited every plugin.** For private personal use on your
  own computer this is not a concern. If you ever share or distribute VANTA Player to other people, review the
  plugin licenses first (see VideoLAN's licensing page: https://www.videolan.org/legal.html ).

Dependencies are pinned in the project and lock files. Before wider distribution, verify license texts, required attribution, corresponding source availability, library replacement and plugin-specific permissions against the exact bundled versions. Check the [VideoLAN guidance](https://www.videolan.org/legal.html), .NET runtime notices, SQLitePCLRaw notices and Inno Setup terms. This inventory is incomplete and does not establish distribution clearance. The public repository retains its personal-use license.

; VANTA Player - Inno Setup script. Built by scripts/build-windows.ps1 (ISCC.exe).
#ifndef AppVersion
  #define AppVersion "5.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\publish"
#endif

#define AppName "Aven Video Player"
#define AppExe  "VantaPlayer.exe"

[Setup]
AppId={{7B3C2F5E-4C1D-4E7A-9F0A-5D2B8E6A1C44}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Aven Video Player
VersionInfoProductName=Aven Video Player
VersionInfoDescription=Aven Video Player Setup
DefaultDirName={autopf}\Aven Video Player
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
OutputBaseFilename=VANTA-Setup
SetupIconFile=..\assets\aven.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Installs for the current user by default (no administrator prompt). The folder stays writable,
; which lets the video engine keep its plugin cache. The wizard offers "all users" if wanted.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ChangesAssociations=yes
CloseApplications=yes
MinVersion=10.0

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Shortcuts:"
Name: "fileassoc"; Description: "Offer Aven Video Player for video files (use Windows ""Default apps"" to make it the default)"; GroupDescription: "File types:"; Flags: unchecked
Name: "audioassoc"; Description: "Offer Aven Video Player for audio files (MP3, FLAC, WAV and more)"; GroupDescription: "File types:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[InstallDelete]
Type: files; Name: "{autoprograms}\Aven.lnk"; Check: IsUpgrade
Type: files; Name: "{autodesktop}\Aven.lnk"; Check: IsUpgrade; Tasks: desktopicon
Type: files; Name: "{autoprograms}\VANTA Player.lnk"; Check: IsUpgrade
Type: files; Name: "{autodesktop}\VANTA Player.lnk"; Check: IsUpgrade; Tasks: desktopicon

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Classes\Applications\VantaPlayer.exe"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#AppName}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\Applications\VantaPlayer.exe\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""
; Registers VANTA as an option under "Open with" (current user or all users, matching the install mode).
; The extension lists below must match MediaFileTypes.cs; a unit test (InstallerAssociationTests) enforces this.
; Video
Root: HKA; Subkey: "Software\Classes\VantaPlayer.Video"; ValueType: string; ValueName: ""; ValueData: "Aven Video Player video"; Flags: uninsdeletekey; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\VantaPlayer.Video\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExe},0"; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\VantaPlayer.Video\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.3gp\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.asf\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.avi\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.divx\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.flv\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.m2ts\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.m4v\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.mkv\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.mov\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.mp4\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.mpeg\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.mpg\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.mts\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.ogv\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.ts\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.vob\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.webm\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.wmv\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Video"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
; Audio
Root: HKA; Subkey: "Software\Classes\VantaPlayer.Audio"; ValueType: string; ValueName: ""; ValueData: "Aven Video Player audio"; Flags: uninsdeletekey; Tasks: audioassoc
Root: HKA; Subkey: "Software\Classes\VantaPlayer.Audio\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExe},0"; Tasks: audioassoc
Root: HKA; Subkey: "Software\Classes\VantaPlayer.Audio\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""; Tasks: audioassoc
Root: HKA; Subkey: "Software\Classes\.aac\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: audioassoc
Root: HKA; Subkey: "Software\Classes\.ac3\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: audioassoc
Root: HKA; Subkey: "Software\Classes\.dts\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: audioassoc
Root: HKA; Subkey: "Software\Classes\.eac3\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: audioassoc
Root: HKA; Subkey: "Software\Classes\.flac\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: audioassoc
Root: HKA; Subkey: "Software\Classes\.m4a\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: audioassoc
Root: HKA; Subkey: "Software\Classes\.mka\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: audioassoc
Root: HKA; Subkey: "Software\Classes\.mp3\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: audioassoc
Root: HKA; Subkey: "Software\Classes\.ogg\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: audioassoc
Root: HKA; Subkey: "Software\Classes\.opus\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: audioassoc
Root: HKA; Subkey: "Software\Classes\.wav\OpenWithProgids"; ValueType: string; ValueName: "VantaPlayer.Audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: audioassoc

[Run]
Filename: "{app}\{#AppExe}"; Description: "Start {#AppName}"; Flags: nowait postinstall skipifsilent

; Your library, history and settings live in %LOCALAPPDATA%\VantaPlayer and are intentionally NOT removed on uninstall.

[Code]
function IsUpgrade: Boolean;
begin
  Result := FileExists(ExpandConstant('{app}\VantaPlayer.exe'));
end;

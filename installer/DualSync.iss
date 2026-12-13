; Build with Inno Setup 7 after publishing the Windows executable.
#ifndef AppVersion
  #error Supply the application version through scripts/build-installer.ps1
#endif

[Setup]
AppId=DualSync.Spotify
AppName=Dual Sync
AppVersion={#AppVersion}
AppPublisher=sethun-r
AppPublisherURL=https://github.com/sethun-r/Dual-Sync-Spotify
AppUpdatesURL=https://github.com/sethun-r/Dual-Sync-Spotify/releases/latest
VersionInfoVersion={#AppVersion}.0
SetupArchitecture=x64
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\DualSyncSpotify
DisableDirPage=yes
DisableProgramGroupPage=yes
WizardStyle=modern dynamic
SetupIconFile=..\src\DualSync\app.ico
UninstallDisplayIcon={app}\DualSync.exe
UninstallDisplayName=Dual Sync (Spotify)
; Match the application mutex so setup never replaces a running copy.
AppMutex=DualSync.Spotify.Personal.1
CloseApplications=no
OutputDir=..\publish
OutputBaseFilename=DualSync-Setup-win-x64
Compression=zip

[Files]
Source: "..\publish\DualSync.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Dual Sync"; Filename: "{app}\DualSync.exe"; WorkingDir: "{app}"; Comment: "Listen together with Spotify over Wi-Fi"
Name: "{userdesktop}\Dual Sync"; Filename: "{app}\DualSync.exe"; WorkingDir: "{app}"; Comment: "Listen together with Spotify over Wi-Fi"

[Run]
Filename: "{app}\DualSync.exe"; WorkingDir: "{app}"; Description: "Open Dual Sync"; Flags: postinstall nowait skipifsilent

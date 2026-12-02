; Inno Setup script. Build it with ..\installer.ps1, which publishes the app first.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define AppName "Local Web Game Player"
#define AppExe "LocalWebGamePlayer.exe"

[Setup]
; AppId identifies the installed app across versions. Never change it.
AppId={{7C0E5B1A-3F2D-4E8B-9A61-D4B27C5E90F3}
AppName={#AppName}
AppVersion={#AppVersion}
VersionInfoVersion={#AppVersion}
; Installs for the current user without administrator rights; "all users" can be chosen in the dialog.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
; The app holds this mutex, so setup and uninstall ask the user to close it first.
AppMutex=LocalWebGamePlayer.Running
SetupIconFile=..\src\LocalWebGamePlayer\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern
; Follow the Windows display language, and ask only when it is neither Korean nor English.
ShowLanguageDialog=auto
Compression=lzma2/max
SolidCompression=yes
OutputDir=..\publish\installer
OutputBaseFilename=LocalWebGamePlayer-Setup-{#AppVersion}

[Languages]
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\publish\win-x64\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Files the single-file executable extracts on first run.
Type: filesandordirs; Name: "{%TEMP}\.net\LocalWebGamePlayer"

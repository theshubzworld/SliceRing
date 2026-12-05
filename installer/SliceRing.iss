; SliceRing Installer Script (Inno Setup 6)
; Hold. Spin. Done.

#define MyAppName "SliceRing"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "SliceRing"
#define MyAppExeName "SliceRing.exe"
#define MyCliExeName "slicering.exe"

[Setup]
AppId={{7E8F3B91-4D2C-4E1A-9A77-2026511CE910}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=SliceRing-Setup-{#MyAppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\SliceRing.App\Assets\SliceRing.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
LicenseFile=..\THIRD_PARTY_NOTICES.md

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional options:"
Name: "startup"; Description: "Start SliceRing automatically with Windows"; GroupDescription: "Additional options:"
Name: "addpath"; Description: "Add 'slicering' CLI to user PATH"; GroupDescription: "Additional options:"

[Files]
Source: "..\dist\publish\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; The CLI lives in its own folder: slicering.exe and SliceRing.exe differ only by case, which Windows treats as the same file.
Source: "..\dist\publish\cli\*"; DestDir: "{app}\cli"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\config\actions.default.json"; DestDir: "{app}\config"; Flags: ignoreversion
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
; Optional staged backends (ffmpeg, ffprobe, 7z, magick, gs) if present during build
Source: "..\dist\backends\*"; DestDir: "{app}\backends"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Comment: "SliceRing — Hold. Spin. Done."
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Comment: "SliceRing — Hold. Spin. Done."; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "SliceRing"; ValueData: """{app}\{#MyAppExeName}"" --minimized"; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch SliceRing in system tray"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurStepChanged(CurStep: TSetupStep);
var
  CurrentPath: string;
  AppDir: string;
begin
  if (CurStep = ssPostInstall) and WizardIsTaskSelected('addpath') then
  begin
    AppDir := ExpandConstant('{app}\cli');
    if RegQueryStringValue(HKCU, 'Environment', 'Path', CurrentPath) then
    begin
      if Pos(Lowercase(AppDir), Lowercase(CurrentPath)) = 0 then
      begin
        if (Length(CurrentPath) > 0) and (CurrentPath[Length(CurrentPath)] <> ';') then
          CurrentPath := CurrentPath + ';';
        RegWriteExpandStringValue(HKCU, 'Environment', 'Path', CurrentPath + AppDir);
      end;
    end
    else
      RegWriteExpandStringValue(HKCU, 'Environment', 'Path', AppDir);
  end;
end;

; Built by build.ps1 -Package
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId={{B0C3B1C6-7E0D-4E1B-8D0F-2F4B6A9D3C22}
AppName=Rima
AppVersion={#AppVersion}
AppVerName=Rima {#AppVersion}
AppPublisher=eymenyilmazturk
AppPublisherURL=https://github.com/eymenyilmazturk/rima
AppSupportURL=https://github.com/eymenyilmazturk/rima/issues
AppUpdatesURL=https://github.com/eymenyilmazturk/rima/releases
VersionInfoVersion={#AppVersion}
; Installs for the current user only, so no administrator prompt is needed.
PrivilegesRequired=lowest
DefaultDirName={autopf}\Rima
DisableProgramGroupPage=yes
DisableDirPage=auto
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.18362
LicenseFile=..\LICENSE
OutputDir=..\dist
OutputBaseFilename=Rima-{#AppVersion}-Setup
SetupIconFile=..\src\app.ico
UninstallDisplayIcon={app}\Rima.exe
UninstallDisplayName=Rima
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; The running app is asked to quit in PrepareToInstall below.
CloseApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[CustomMessages]
en.Startup=Start Rima with Windows
tr.Startup=Rima Windows ile başlasın
en.RemoveSettings=Remove your Rima settings as well?
tr.RemoveSettings=Rima ayarların da silinsin mi?

[Tasks]
Name: "startup"; Description: "{cm:Startup}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\build\Rima.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Rima"; Filename: "{app}\Rima.exe"
Name: "{autodesktop}\Rima"; Filename: "{app}\Rima.exe"; Tasks: desktopicon

[Registry]
; The same value the app's own "Start with Windows" switch uses.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Rima"; ValueData: """{app}\Rima.exe"" --tray"; Tasks: startup

[Run]
Filename: "{app}\Rima.exe"; Description: "{cm:LaunchProgram,Rima}"; Flags: nowait postinstall skipifsilent

[Code]
procedure QuitApp;
var
  Code: Integer;
begin
  if FileExists(ExpandConstant('{app}\Rima.exe')) then
    Exec(ExpandConstant('{app}\Rima.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  QuitApp;
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Value: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    QuitApp;
    // Leave the entry alone if it belongs to a copy somewhere else.
    if RegQueryStringValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Rima', Value) and (Pos(Lowercase(ExpandConstant('{app}\')), Lowercase(Value)) > 0) then
      RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Rima');
  end;
  if (CurUninstallStep = usPostUninstall) and DirExists(ExpandConstant('{userappdata}\Rima')) and not UninstallSilent then
    if MsgBox(ExpandConstant('{cm:RemoveSettings}'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
    begin
      DeleteFile(ExpandConstant('{userappdata}\Rima\settings.ini'));
      DeleteFile(ExpandConstant('{userappdata}\Rima\error.log'));
      RemoveDir(ExpandConstant('{userappdata}\Rima'));
    end;
end;

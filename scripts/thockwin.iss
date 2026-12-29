; Inno Setup 6 script for Thock for Windows (portable single exe).
; Build: powershell -File scripts\build-installer.ps1
#ifndef MyAppVersion
  #define MyAppVersion "1.1.0"
#endif

[Setup]
AppId={{8E2F4A61-3B92-4C8B-9C55-4F0B5C0A7D11}
AppName=Thock for Windows
AppVersion={#MyAppVersion}
AppPublisher=ThockWin (port of Thock by kamillobinski)
AppPublisherURL=https://thockapp.com
AppSupportURL=https://github.com/kamillobinski/thock-soundpacks
DefaultDirName={autopf}\ThockWin
DefaultGroupName=Thock for Windows
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputBaseFilename=ThockWin-Setup-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
UninstallDisplayIcon={app}\ThockWin.exe
SetupIconFile=..\src\ThockWin\Resources\thock.ico

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Files]
Source: "..\dist\ThockWin.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion isreadme
Source: "..\CHANGELOG.md"; DestDir: "{app}"; Flags: ignoreversion

[Tasks]
Name: "desktopicon"; Description: "Ярлык на рабочем столе"; GroupDescription: "Ярлыки:"
Name: "autostart"; Description: "Запускать при входе в Windows (тихо, в трей)"; GroupDescription: "Автозапуск:"

[Icons]
Name: "{autoprograms}\Thock for Windows"; Filename: "{app}\ThockWin.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Thock for Windows"; Filename: "{app}\ThockWin.exe"; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{autostart}\ThockWin (tray).lnk"; Filename: "{app}\ThockWin.exe"; Parameters: "--background"; WorkingDir: "{app}"; Tasks: autostart

[Run]
Filename: "{app}\ThockWin.exe"; Description: "Запустить Thock for Windows"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\ThockWin.exe"; Parameters: "--selftest"; Flags: runhidden skipifdoesntexist; RunOnceId: "None"

[UninstallDelete]
Type: files; Name: "{autoprograms}\Thock for Windows.lnk"
Type: files; Name: "{autodesktop}\Thock for Windows.lnk"
Type: files; Name: "{autostart}\ThockWin (tray).lnk"

[Code]
// Удаление автозапуска из HKCU\...\Run при деинсталляции (пользователь мог включить его в настройках)
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  RunKey: string;
begin
  if CurUninstallStep = usUninstall then
  begin
    RunKey := 'Software\Microsoft\Windows\CurrentVersion\Run';
    RegDeleteValue(HKCU, RunKey, 'ThockWin');
  end;
end;

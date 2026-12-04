#ifndef AppVersion
  #define AppVersion "0.2.0"
#endif

[Setup]
AppId={{8E4B2C71-5A3D-4F6E-9B12-7C0D3A9E5F41}
AppName=AIMonitor Mini
AppVersion={#AppVersion}
AppPublisher=Apichart Chantanis
DefaultDirName={localappdata}\Programs\AIMonitorMini
DefaultGroupName=AIMonitor Mini
PrivilegesRequired=lowest
CloseApplications=yes
OutputDir=..\installer_out
OutputBaseFilename=AIMonitorMini Setup {#AppVersion}
SetupIconFile=..\assets\icon.ico
UninstallDisplayIcon={app}\AIMonitorMini.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Files]
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\PRIVACY.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\AIMonitor Mini"; Filename: "{app}\AIMonitorMini.exe"
Name: "{group}\Flash ESP32 board"; Filename: "{app}\AIMonitorMini.exe"; Parameters: "--flash"
Name: "{group}\Uninstall AIMonitor Mini"; Filename: "{uninstallexe}"

[Run]
Filename: "{app}\AIMonitorMini.exe"; Description: "Start AIMonitor Mini"; Flags: postinstall nowait skipifsilent
Filename: "{app}\AIMonitorMini.exe"; Parameters: "--flash"; Description: "Flash the ESP32 board now"; Flags: postinstall unchecked nowait skipifsilent

[UninstallRun]
Filename: "taskkill"; Parameters: "/F /T /IM AIMonitorMini.exe"; Flags: runhidden; RunOnceId: "KillAIMonitorMini"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  AppPath: string;
  Params: string;
  ResultCode: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    AppPath := ExpandConstant('{app}');
    StringChangeEx(AppPath, '''', '''''', True);
    Params := '-NoProfile -ExecutionPolicy Bypass -Command "Get-CimInstance Win32_Process -Filter \"Name=''esptool.exe''\" | Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith(''' + AppPath + '\'', [StringComparison]::OrdinalIgnoreCase) } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }"';
    Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'AIMonitorMini');
  end;
end;

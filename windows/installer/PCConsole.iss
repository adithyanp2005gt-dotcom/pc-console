; Inno Setup 6 Installer Script for PC Console Windows Agent
#define MyAppName "PC Console Agent"
#define MyAppVersion "1.0.2"
#define MyAppPublisher "Adithyan P"
#define MyAppURL "https://github.com/adithyanp2005gt-dotcom/pc-console"
#define MyAppExeName "PCConsole.Agent.exe"

[Setup]
AppId={{6F5B789A-4E8D-4C2B-9A3D-5F1A7B3C9D01}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={autopf}\PC Console
DefaultGroupName=PC Console
DisableProgramGroupPage=yes
PrivilegesRequired=admin
OutputDir=..\dist\installer
OutputBaseFilename=PCConsoleSetup-v{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "autostart"; Description: "Run PC Console silently in the background as Administrator from Windows startup"; GroupDescription: "Background & Hardware Sensors:"; Flags: checkedonce
Name: "pawnio"; Description: "Install PawnIO driver (required for CPU Package Power & deep MSR sensors)"; GroupDescription: "Background & Hardware Sensors:"; Flags: checkedonce
Name: "firewall"; Description: "Allow Private Wi-Fi LAN connections on port 48920 in Windows Firewall"; GroupDescription: "Network Access:"; Flags: checkedonce
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\dist\portable\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "Manage-PCConsoleSetup.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\prereqs\PawnIO_setup.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall; Tasks: pawnio; Check: not IsPawnIOInstalled

[Icons]
Name: "{group}\{#MyAppName} (Background)"; Filename: "{app}\{#MyAppExeName}"; Parameters: "--elevated"
Name: "{group}\Open QR Pairing Portal"; Filename: "http://127.0.0.1:48921/"
Name: "{group}\{#MyAppName} (Live Console Log)"; Filename: "{app}\{#MyAppExeName}"; Parameters: "--console --elevated"
Name: "{group}\Stop {#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Parameters: "--stop --elevated"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Parameters: "--elevated"; Tasks: desktopicon

[Run]
Filename: "http://127.0.0.1:48921/"; Description: "Open QR Pairing Portal in browser to pair your phone"; Flags: shellexec nowait postinstall skipifsilent

[UninstallRun]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\Manage-PCConsoleSetup.ps1"" -Action Uninstall -InstallDir ""{app}"""; Flags: runhidden waituntilterminated; RunOnceId: "PCConsoleCleanup"

[Code]
function IsPawnIOInstalled(): Boolean;
begin
  Result := RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\PawnIO');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  Exec('cmd.exe', '/C schtasks /End /TN "PC Console Agent" >nul 2>&1 & net stop PCConsoleAgent >nul 2>&1 & taskkill /F /IM PCConsole.Agent.exe >nul 2>&1', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(500);
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
  PawnIoExe, PsArgs: String;
begin
  if CurStep = ssPostInstall then
  begin
    if WizardIsTaskSelected('pawnio') and (not IsPawnIOInstalled()) then
    begin
      PawnIoExe := ExpandConstant('{tmp}\PawnIO_setup.exe');
      if FileExists(PawnIoExe) then
      begin
        Exec(PawnIoExe, '-install -silent', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
      end;
    end;

    PsArgs := '-NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{app}\Manage-PCConsoleSetup.ps1') + '" -Action Install -InstallDir "' + ExpandConstant('{app}') + '" -StartNow';
    if WizardIsTaskSelected('autostart') then
      PsArgs := PsArgs + ' -InstallStartupTask';
    if WizardIsTaskSelected('firewall') then
      PsArgs := PsArgs + ' -ConfigureFirewall';

    Exec('powershell.exe', PsArgs, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;
end;

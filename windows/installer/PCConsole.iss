; Inno Setup 6 Installer Script for PC Console Windows Agent
#define MyAppName "PC Console Agent"
#define MyAppVersion "1.0.1"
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
DefaultDirName={localappdata}\Programs\PC Console
DefaultGroupName=PC Console
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist\installer
OutputBaseFilename=PCConsoleSetup-v{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "Start PC Console Agent automatically when Windows signs in"; GroupDescription: "Startup Options:"

[Files]
Source: "..\dist\portable\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{#MyAppName} (Full Sensors - Admin)"; Filename: "{app}\{#MyAppExeName}"; Parameters: "--elevated"
Name: "{group}\Open QR Pairing Portal"; Filename: "http://127.0.0.1:48921/"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "PCConsoleAgent"; ValueData: """{app}\{#MyAppExeName}"" --no-browser"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName} and open QR Pairing"; Flags: nowait postinstall skipifsilent

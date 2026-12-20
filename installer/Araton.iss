; Built by build.ps1. Installs for the current user only, so Windows never asks for an administrator.
#ifndef Version
  #define Version "0.0.0"
#endif
[Setup]
AppId={{5C0C1B9E-6C0B-4E0C-9D3B-0B7A4E5F2A61}
AppName=Araton
AppVersion={#Version}
AppVerName=Araton {#Version}
AppPublisher=Kaanahmet070
AppPublisherURL=https://github.com/Kaanahmet070/araton
AppSupportURL=https://github.com/Kaanahmet070/araton/issues
VersionInfoVersion={#Version}
DefaultDirName={localappdata}\Programs\Araton
DisableProgramGroupPage=yes
DisableDirPage=yes
DisableReadyPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.18362
OutputDir=..\dist
OutputBaseFilename=Araton-Setup-{#Version}
SetupIconFile=..\src\Araton\araton.ico
UninstallDisplayIcon={app}\Araton.exe
UninstallDisplayName=Araton
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=no

[Languages]
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
tr.Startup=Windows ile birlikte başlat (ışığın her açılışta geri gelir)
en.Startup=Start with Windows (your light comes back every time)
tr.Busy=Araton hâlâ açık. Saatin yanındaki simgesinden kapatıp yeniden dene.
en.Busy=Araton is still running. Quit it from its icon next to the clock and try again.

[Tasks]
Name: "startup"; Description: "{cm:Startup}"; Check: FirstInstall
Name: "desktop"; Description: "{cm:CreateDesktopIcon}"; Check: FirstInstall

[Files]
Source: "..\src\Araton\bin\Release\net48\Araton.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\src\Araton\bin\Release\net48\Araton.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Araton"; Filename: "{app}\Araton.exe"
Name: "{autodesktop}\Araton"; Filename: "{app}\Araton.exe"; Tasks: desktop

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Araton"; ValueData: """{app}\Araton.exe"" --tray"; Tasks: startup

[Run]
Filename: "{app}\Araton.exe"; Description: "{cm:LaunchProgram,Araton}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: files; Name: "{app}\*"

[Code]
function FirstInstall: Boolean;
begin
  Result := not FileExists(ExpandConstant('{localappdata}\Programs\Araton\Araton.exe'));
end;

// There is no separate Ready page, so the button that starts the installation has to say so.
procedure CurPageChanged(Page: Integer);
begin
  if (Page = wpSelectTasks) or (Page = wpReady) then WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
end;

// A running copy gives the keyboard back before its file is replaced or removed.
function Quit(const Exe: String): Boolean;
var Code: Integer;
begin
  Result := not FileExists(Exe);
  if not Result then Result := Exec(Exe, '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  if not Quit(ExpandConstant('{app}\Araton.exe')) then Result := CustomMessage('Busy');
end;

function InitializeUninstall: Boolean;
begin
  Result := Quit(ExpandConstant('{app}\Araton.exe'));
  if not Result then SuppressibleMsgBox(CustomMessage('Busy'), mbError, MB_OK, IDOK);
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if Step = usUninstall then
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Araton');
  if (Step = usPostUninstall) and not UninstallSilent then
    DelTree(ExpandConstant('{userappdata}\Araton'), True, True, True);
end;

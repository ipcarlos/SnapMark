; SnapMark installer (Inno Setup 6). Built by ../build.ps1, which publishes the app to ..\publish first.
#define AppName "SnapMark"
#ifndef AppVersion
  #define AppVersion "1.3.1"
#endif
#define AppExe "SnapMark.exe"

[Setup]
AppId={{6F3E2B8A-4C1D-4E7A-9B52-1A7C3D9E5F21}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=SnapMark
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=SnapMark-Setup-{#AppVersion}
SetupIconFile=..\src\SnapMark\Assets\snapmark.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=force
RestartApplications=no

[Tasks]
Name: "startup"; Description: "Start SnapMark when Windows starts"; GroupDescription: "Options:"
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Options:"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\Uninstall {#AppName}"; Filename: "{uninstallexe}"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "SnapMark"; ValueData: """{app}\{#AppExe}"" --tray"; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\{#AppExe}"; Description: "Launch {#AppName}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\{#AppExe}"; Flags: nowait skipifnotsilent; Check: IsAppUpdate

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM {#AppExe}"; Flags: runhidden; RunOnceId: "KillSnapMark"

[UninstallDelete]
Type: filesandordirs; Name: "{userappdata}\SnapMark"

[Code]
function IsAppUpdate(): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/SNAPMARKUPDATE') = 0 then
      Result := True;
end;

// The app is framework-dependent (tiny download). Make sure the .NET 8 Desktop Runtime is present.
function HasDesktopRuntime8(): Boolean;
var
  FindRec: TFindRec;
begin
  Result := False;
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\8.*'), FindRec) then
  begin
    Result := True;
    FindClose(FindRec);
  end;
end;

function InitializeSetup(): Boolean;
var
  ErrorCode: Integer;
  I: Integer;
begin
  Result := True;
  if IsAppUpdate() then
  begin
    for I := 1 to 100 do
    begin
      if not CheckForMutexes('SnapMark.SingleInstance.v1') then Break;
      Sleep(100);
    end;
    if CheckForMutexes('SnapMark.SingleInstance.v1') then
    begin
      Result := False;
      Exit;
    end;
  end;
  if not HasDesktopRuntime8() then
  begin
    if MsgBox('SnapMark needs the Microsoft .NET 8 Desktop Runtime (x64), which is not installed.' + #13#10#13#10 +
              'Open the download page now? Install it and run this setup again.', mbConfirmation, MB_YESNO) = IDYES then
      ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/8.0/runtime', '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
    Result := False;
  end;
end;

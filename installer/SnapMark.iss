; SnapMark installer (Inno Setup 6). Built by ../build.ps1, which publishes the app to ..\publish first.
#define AppName "SnapMark"
#ifndef AppVersion
  #define AppVersion "1.4.2"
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
WizardStyle=modern dark
DisableWelcomePage=no
WizardImageFile=..\dist\welcome.png
WizardSmallImageFile=..\dist\brand.png
WizardImageStretch=yes
ShowLanguageDialog=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=force
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[CustomMessages]
en.Startup=Start SnapMark when Windows starts
es.Startup=Iniciar SnapMark con Windows
en.Shortcut=Create a desktop shortcut
es.Shortcut=Crear un acceso directo en el escritorio
en.Launch=Launch SnapMark
es.Launch=Abrir SnapMark
en.RemoveData=Also remove your local screenshot history, downloaded models and update files?
es.RemoveData=¿Eliminar también el historial local de capturas, los modelos y las actualizaciones descargadas?
[Messages]
en.WelcomeLabel1=Welcome to SnapMark
es.WelcomeLabel1=Te damos la bienvenida a SnapMark
en.WelcomeLabel2=Capture, annotate and copy with Ctrl + Print Screen.%n%nImage editing runs on your PC. History saves up to 30 captures locally by default. You can turn it off in Settings.
es.WelcomeLabel2=Pulsa Ctrl + Impr Pant para empezar a capturar y anotar.%n%nLas imágenes se editan en tu equipo. El historial guarda hasta 30 capturas de forma local. Puedes desactivarlo en Ajustes.

[Tasks]
Name: "startup"; Description: "{cm:Startup}"
Name: "desktopicon"; Description: "{cm:Shortcut}"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\Uninstall {#AppName}"; Filename: "{uninstallexe}"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "SnapMark"; ValueData: """{app}\{#AppExe}"" --tray"; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:Launch}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\{#AppExe}"; Flags: nowait skipifnotsilent; Check: IsAppUpdate

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM {#AppExe}"; Flags: runhidden; RunOnceId: "KillSnapMark"

[UninstallDelete]
Type: filesandordirs; Name: "{userappdata}\SnapMark"

[Code]
procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if (Step = usPostUninstall) and not UninstallSilent then
    if MsgBox(CustomMessage('RemoveData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
    begin
      DelTree(ExpandConstant('{localappdata}\SnapMark\History'), True, True, True);
      DelTree(ExpandConstant('{localappdata}\SnapMark\Models'), True, True, True);
      DelTree(ExpandConstant('{localappdata}\SnapMark\Updates'), True, True, True);
      DelTree(ExpandConstant('{localappdata}\SnapMark\WebView2'), True, True, True);
    end;
end;

function IsAppUpdate(): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/SNAPMARKUPDATE') = 0 then
      Result := True;
end;

#ifndef BundleRuntime
  #define BundleRuntime "false"
#endif
// Make sure the .NET 10 Desktop Runtime is present.
function HasDesktopRuntime10(): Boolean;
var
  FindRec: TFindRec;
begin
  Result := False;
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), FindRec) then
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
#if BundleRuntime != "true"
  if not HasDesktopRuntime10() then
  begin
    if MsgBox('SnapMark needs the Microsoft .NET 10 Desktop Runtime (x64), which is not installed.' + #13#10#13#10 +
              'Open the download page now? Install it and run this setup again.', mbConfirmation, MB_YESNO) = IDYES then
      ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/10.0/runtime', '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
    Result := False;
  end;
#endif
end;

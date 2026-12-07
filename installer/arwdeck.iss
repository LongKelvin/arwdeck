; ARW DECK installer (Inno Setup 6). Build with installer\build.ps1.
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
; /DStandalone=1 builds the self-contained variant (bundles .NET, no runtime needed) from ..\dist-standalone
#ifdef Standalone
  #define SourceDir "..\dist-standalone"
  #define Suffix "-standalone"
#else
  #define SourceDir "..\dist"
  #define Suffix ""
#endif
#define AppName "ARW DECK"
#define AppExe "ArwDeck.exe"

[Setup]
AppId={{2C18EBD6-53A5-4044-A77F-B8DBB708137B}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=LongKelvin
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; per-user install by default (no admin prompt); "Install for all users" is offered in a dialog
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=output
OutputBaseFilename=arwdeck-setup-{#AppVersion}{#Suffix}
SetupIconFile=..\brand\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

; Same AppId as the old names ("Sony Media Manager", "Darkslide"), so an existing install is upgraded in place.
[InstallDelete]
Type: files; Name: "{app}\SonyMediaManager.exe"
Type: files; Name: "{autoprograms}\Sony Media Manager.lnk"
Type: files; Name: "{autodesktop}\Sony Media Manager.lnk"
Type: files; Name: "{app}\Darkslide.exe"
Type: files; Name: "{autoprograms}\Darkslide.lnk"
Type: files; Name: "{autodesktop}\Darkslide.lnk"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
; the built-in looks (one folder per brand); user-added .cube files live in %LOCALAPPDATA%\ArwDeck\luts and are kept on uninstall
Source: "..\src\ArwDeck.App\luts\*"; DestDir: "{app}\luts"; Flags: ignoreversion recursesubdirs
; on-device AI: CLIP prompt embeddings + the vision model (tools\fetch-models.ps1; build.ps1 fetches it)
Source: "{#SourceDir}\Prompts\*"; DestDir: "{app}\Prompts"; Flags: ignoreversion
Source: "..\models\clip-vit-b32\vision_model_fp16.onnx"; DestDir: "{app}\models\clip-vit-b32"; Flags: ignoreversion
Source: "..\src\ArwDeck.Ai\ThirdParty\CLIP-LICENSE.txt"; DestDir: "{app}\models\clip-vit-b32"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
// The app is framework-dependent: it needs the .NET 10 Desktop Runtime (x64).
function HasDesktopRuntime10: Boolean;
var
  FindRec: TFindRec;
begin
  Result := FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), FindRec);
  if Result then FindClose(FindRec);
end;

function InitializeSetup: Boolean;
var
  ErrorCode: Integer;
begin
  Result := True;
#ifdef Standalone
  exit; // .NET is bundled
#endif
  if not HasDesktopRuntime10 then
  begin
    if MsgBox('ARW DECK needs the .NET 10 Desktop Runtime (x64), which is not installed.' + #13#10#13#10 +
              'Open the download page now? Install it, then run this setup again.',
              mbConfirmation, MB_YESNO) = IDYES then
      ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/10.0', '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
    Result := False;
  end;
end;

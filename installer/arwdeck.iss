; Arw Deck installer (Inno Setup 6). Build with installer\build.ps1.
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
; /DStandalone=1 builds the self-contained variant (bundles .NET, no runtime needed) from ..\dist-standalone
; /DDesktop=1 builds the Avalonia client (src\ArwDeck.Desktop, self-contained) from ..\dist-desktop-win. It has its own
; AppId, name and folder, so it installs next to the WPF app instead of replacing it.
#ifdef Desktop
  #define SourceDir "..\dist-desktop-win"
  #define Suffix "-avalonia"
  #define AppName "Arw Deck (Avalonia)"
  #define AppExe "arwdeck.exe"
  #define AppGuid "{{7B4E0C52-9D3A-4F61-A8E5-3C1D6F2B9A07}"
  #define LutSource SourceDir + "\luts\*"
#else
  #define AppName "Arw Deck"
  #define AppExe "ArwDeck.exe"
  #define AppGuid "{{2C18EBD6-53A5-4044-A77F-B8DBB708137B}"
  #define LutSource "..\src\ArwDeck.App\luts\*"
  #ifdef Standalone
    #define SourceDir "..\dist-standalone"
    #define Suffix "-standalone"
  #else
    #define SourceDir "..\dist"
    #define Suffix ""
  #endif
#endif
; The AI model is downloaded by setup on the user's PC (not bundled: keeps the installer small). build.ps1 passes
; these from tools\models.json, the single source of the pinned URL and hash.
#ifndef ModelUrl
  #error Build with installer\build.ps1: it passes the AI model's URL and SHA-256 from tools\models.json.
#endif

[Setup]
AppId={#AppGuid}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
VersionInfoVersion={#AppVersion}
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
Name: "aimodel"; Description: "Download the on-device AI model ({#ModelMB} MB, details on the next page)"; GroupDescription: "On-device AI:"

[Files]
#ifdef Desktop
; multi-file publish (Avalonia + native Skia/ONNX libraries); luts, Prompts and models are handled below
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "luts\*,Prompts\*,models\*"; Flags: ignoreversion recursesubdirs
#else
Source: "{#SourceDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
#endif
; the built-in looks (one folder per brand); user-added .cube files live in %LOCALAPPDATA%\ArwDeck\luts and are kept on uninstall
Source: "{#LutSource}"; DestDir: "{app}\luts"; Flags: ignoreversion recursesubdirs
; on-device AI: CLIP prompt embeddings (small, always) and the model, downloaded during setup into {tmp} (see [Code])
Source: "{#SourceDir}\Prompts\*"; DestDir: "{app}\Prompts"; Flags: ignoreversion
Source: "{tmp}\{#ModelFile}"; DestDir: "{app}\models\{#ModelFolder}"; Flags: external ignoreversion; Check: ModelDownloaded
Source: "..\src\ArwDeck.Ai\ThirdParty\CLIP-LICENSE.txt"; DestDir: "{app}\models\{#ModelFolder}"; DestName: "LICENSE.txt"; Flags: ignoreversion
; the user guide (Help > User guide)
Source: "..\docs\Arw-Deck-User-Guide.pdf"; DestDir: "{app}\docs"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
var
  ModelNoticePage: TOutputMsgMemoWizardPage;
  DownloadPage: TDownloadWizardPage;
  ModelOk: Boolean;          // downloaded this run: [Files] installs it
  ModelChecked: Boolean;     // ModelPresent computed (hashing 168 MB takes about a second)
  ModelPresentCache: Boolean;

function ModelTarget: String;
begin
  Result := ExpandConstant('{app}\models\{#ModelFolder}\{#ModelFile}');
end;

// Already installed and intact (an update): nothing to download.
function ModelPresent: Boolean;
begin
  if not ModelChecked then
  begin
    ModelPresentCache := FileExists(ModelTarget) and (CompareText(GetSHA256OfFile(ModelTarget), '{#ModelSha256}') = 0);
    ModelChecked := True;
  end;
  Result := ModelPresentCache;
end;

function ModelDownloaded: Boolean;
begin
  Result := ModelOk;
end;

function OnDownloadProgress(const Url, FileName: String; const Progress, ProgressMax: Int64): Boolean;
begin
  Result := True;
end;

procedure InitializeWizard;
begin
  ModelNoticePage := CreateOutputMsgMemoPage(wpSelectTasks,
    'Additional download', 'Setup will download the on-device AI model and the data the app needs for it.',
    'Please read before continuing:',
    'What is downloaded' + #13#10 +
    '  The CLIP ViT-B/32 image model by OpenAI (MIT licence), {#ModelMB} MB, from' + #13#10 +
    '  huggingface.co/{#ModelRepo}' + #13#10 +
    '  It is not part of this installer, which keeps the download of Arw Deck small.' + #13#10 + #13#10 +
    'How' + #13#10 +
    '  One fixed version of the file, checked by its SHA-256 fingerprint before it is installed.' + #13#10 +
    '  It is an ordinary file download: Hugging Face sees the request like any website does,' + #13#10 +
    '  but nothing about you or your photos is sent.' + #13#10 + #13#10 +
    'What it is for' + #13#10 +
    '  Topics (tag photos by season and subject), and recognising the scene in Auto edit.' + #13#10 +
    '  The model runs only on this PC. Your photos never leave your computer.' + #13#10 + #13#10 +
    'Without it' + #13#10 +
    '  Arw Deck works normally; Find duplicates and Auto edit''s exposure and tone still work.' + #13#10 +
    '  To skip the download, go Back and untick "Download the on-device AI model".' + #13#10 +
    '  You can add it later by running this setup again.');
  DownloadPage := CreateDownloadPage('Downloading the AI model',
    'Downloading {#ModelMB} MB from huggingface.co. This depends on your connection.', @OnDownloadProgress);
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = ModelNoticePage.ID) and (not WizardIsTaskSelected('aimodel') or ModelPresent);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID <> wpReady) or not WizardIsTaskSelected('aimodel') or ModelPresent then exit;

  DownloadPage.Clear;
  // Verified against the pinned SHA-256: a different or damaged file fails the download.
  DownloadPage.Add('{#ModelUrl}', '{#ModelFile}', '{#ModelSha256}');
  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
      ModelOk := True;
    except
      if DownloadPage.AbortedByUser then
      begin
        // Back to the Ready page: the user can retry, or go back and untick the download.
        SuppressibleMsgBox('Download stopped. Click Install to try again, or go Back and untick ' +
          '"Download the on-device AI model" to install without it.', mbInformation, MB_OK, IDOK);
        Result := False;
      end
      else
        SuppressibleMsgBox('The AI model could not be downloaded:' + #13#10 + GetExceptionMessage + #13#10 + #13#10 +
          'Setup continues without it. Arw Deck works normally; Topics and scene detection need the model. ' +
          'Run this setup again later to add it.', mbInformation, MB_OK, IDOK);
    end;
  finally
    DownloadPage.Hide;
  end;
end;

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
#if defined(Standalone) || defined(Desktop)
  exit; // .NET is bundled
#endif
  if not HasDesktopRuntime10 then
  begin
    if MsgBox('Arw Deck needs the .NET 10 Desktop Runtime (x64), which is not installed.' + #13#10#13#10 +
              'Open the download page now? Install it, then run this setup again.',
              mbConfirmation, MB_YESNO) = IDYES then
      ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/10.0', '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
    Result := False;
  end;
end;

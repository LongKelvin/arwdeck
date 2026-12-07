# Builds Arw Deck installers into installer\output, one or more operating systems at a time. Examples:
#   .\installer\build.ps1                       Windows (default): setup .exe, small + standalone
#   .\installer\build.ps1 -Windows              same, explicit
#   .\installer\build.ps1 -WindowsAvalonia      Windows setup .exe of the Avalonia client (installs next to the WPF app)
#   .\installer\build.ps1 -Linux                Linux tar.gz (x64; -LinuxArch to change)
#   .\installer\build.ps1 -Mac                  macOS .app zip (needs a Mac host)
#   .\installer\build.ps1 -All                  every OS this machine can build
#   .\installer\build.ps1 -Windows -Linux       any combination
#   .\installer\build.ps1 -Linux -LinuxArch x64,arm64
#
# Windows (WPF app, ArwDeck.App), built with Inno Setup 6, version + build number in the file name:
#   arwdeck-setup-<version>.<build>.exe             small, needs the .NET 10 Desktop Runtime
#   arwdeck-setup-<version>.<build>-standalone.exe  self-contained, .NET bundled
# Linux / macOS (native Avalonia app, ArwDeck.Desktop) are packaged by installer\desktop\build.sh, run here through
# Git Bash (or any bash). Both are self-contained; there is no Wine route any more.
#   arwdeck-<version>.<build>-linux-<arch>.tar.gz   unpack, run ./arwdeck/install.sh
#   ArwDeck-<version>.<build>-osx-<arch>.zip        "Arw Deck.app", unsigned
# macOS bundles need a Mac: only there do they get the icon and the executable bit. On Windows, -Mac is refused
# and -All skips it (CI builds it on a macOS runner). A Linux tarball built on Windows loses the executable bit;
# install.sh restores it.
#
# No bundled AI model: the installers download it on the user's PC (URL and SHA-256 from tools\models.json).
[CmdletBinding()]
param(
    [switch]$Windows,
    [switch]$WindowsAvalonia,
    [switch]$Linux,
    [switch]$Mac,
    [switch]$All,
    [ValidateSet('x64', 'arm64')] [string[]]$LinuxArch = 'x64',
    [ValidateSet('x64', 'arm64')] [string[]]$MacArch = 'arm64'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$onWindows = $env:OS -eq 'Windows_NT'

if (-not ($Windows -or $WindowsAvalonia -or $Linux -or $Mac -or $All)) { $Windows = $true }   # no flag: what this script always did
if ($All) { $Windows = $onWindows; $WindowsAvalonia = $onWindows; $Linux = $true; $Mac = $true }
if (($Windows -or $WindowsAvalonia) -and -not $onWindows) { throw "the Windows installer needs a Windows host (Inno Setup)" }
if ($Mac -and $onWindows) {
    if ($All) { Write-Warning "skipping macOS: build it on a Mac or in CI (installer/desktop/build.sh mac)"; $Mac = $false }
    else { throw "the macOS bundle needs a Mac host (installer/desktop/build.sh mac); on Windows it would lack the icon and executable bit" }
}

[xml]$proj = Get-Content "$root\Directory.Build.props"
$version = ($proj.Project.PropertyGroup | Where-Object Version | Select-Object -First 1).Version
# Build number = commit count: grows with every commit, the same on any clone of the same commit.
$build = (git -C $root rev-list --count HEAD).Trim()
if ($LASTEXITCODE -or $build -notmatch '^\d+$') { throw "couldn't count commits for the build number (is git installed?)" }
$fullVersion = "$version.$build"
Write-Host "Arw Deck $fullVersion"

function Get-Iscc {
    $iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { throw "Inno Setup 6 not found (https://jrsoftware.org/isdl.php)" }
    return $iscc
}

function Get-ModelDefines {
    $m = Get-Content "$root\tools\models.json" -Raw | ConvertFrom-Json
    if (@($m.ship).Count -ne 1) { throw "setup downloads exactly one model file; tools\models.json lists $(@($m.ship).Count)" }
    $model = @($m.ship)[0]
    return @(
        "/DModelUrl=https://huggingface.co/$($m.repo)/resolve/$($m.revision)/$($model.path)"
        "/DModelSha256=$($model.sha256)"
        "/DModelFile=$(Split-Path $model.path -Leaf)"
        "/DModelFolder=$($m.folder)"
        "/DModelRepo=$($m.repo)"
        "/DModelMB=$([math]::Round($model.bytes / 1MB))"
    )
}

function Build-Windows {
    $app = "$root\src\ArwDeck.App\ArwDeck.App.csproj"
    $modelDefines = Get-ModelDefines
    $iscc = Get-Iscc
    Write-Host "== Windows x64 (WPF)"
    dotnet publish $app -c Release -r win-x64 --self-contained false -p:BuildNumber=$build `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "$root\dist"
    if ($LASTEXITCODE) { throw "publish failed" }
    dotnet publish $app -c Release -r win-x64 --self-contained true -p:BuildNumber=$build `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "$root\dist-standalone"
    if ($LASTEXITCODE) { throw "standalone publish failed" }

    & $iscc "/DAppVersion=$fullVersion" @modelDefines "$PSScriptRoot\arwdeck.iss"
    if ($LASTEXITCODE) { throw "ISCC failed" }
    & $iscc "/DAppVersion=$fullVersion" "/DStandalone=1" @modelDefines "$PSScriptRoot\arwdeck.iss"
    if ($LASTEXITCODE) { throw "ISCC (standalone) failed" }
}

function Build-WindowsAvalonia {
    $app = "$root\src\ArwDeck.Desktop\ArwDeck.Desktop.csproj"
    $modelDefines = Get-ModelDefines
    $iscc = Get-Iscc
    Write-Host "== Windows x64 (Avalonia)"
    if (Test-Path "$root\dist-desktop-win") { Remove-Item "$root\dist-desktop-win" -Recurse -Force }
    # Self-contained, multi-file. No AI model (setup downloads it), no PDBs (libSkiaSharp.pdb alone is 80 MB).
    dotnet publish $app -c Release -r win-x64 --self-contained true -p:BuildNumber=$build `
        -p:IncludeAiModel=false -p:DebugType=none -p:DebugSymbols=false -o "$root\dist-desktop-win" -nologo -v q
    if ($LASTEXITCODE) { throw "Avalonia publish failed" }
    & $iscc "/DAppVersion=$fullVersion" "/DDesktop=1" @modelDefines "$PSScriptRoot\arwdeck.iss"
    if ($LASTEXITCODE) { throw "ISCC (Avalonia) failed" }
}

function Find-Bash {
    if (-not $onWindows) { return 'bash' }
    # Not System32\bash.exe: that is WSL's launcher, which can't see Windows tools or paths the same way.
    $git = Get-Command git -ErrorAction SilentlyContinue
    $cands = @("$env:ProgramFiles\Git\bin\bash.exe", "${env:ProgramFiles(x86)}\Git\bin\bash.exe")
    if ($git) { $cands = @((Join-Path (Split-Path (Split-Path $git.Source)) 'bin\bash.exe')) + $cands }
    $b = $cands | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
    if (-not $b) { throw "bash not found: install Git for Windows (Git Bash) to build the Linux package" }
    return $b
}

function Build-Desktop([string[]]$rids) {
    $bash = Find-Bash
    Push-Location $root
    try {
        & $bash installer/desktop/build.sh @rids   # relative path: no Windows -> POSIX path translation needed
        if ($LASTEXITCODE) { throw "installer/desktop/build.sh failed" }
    } finally { Pop-Location }
}

if ($Windows) { Build-Windows }
if ($WindowsAvalonia) { Build-WindowsAvalonia }
$rids = @()
if ($Linux) { $rids += $LinuxArch | ForEach-Object { "linux-$_" } }
if ($Mac) { $rids += $MacArch | ForEach-Object { "osx-$_" } }
if ($rids) { Build-Desktop $rids }

Write-Host "Done. Output in $root\installer\output"

# Builds two installers in installer\output:
#   arwdeck-setup-<version>.<build>.exe           small, needs the .NET 10 Desktop Runtime
#   arwdeck-setup-<version>.<build>-standalone.exe  self-contained, .NET bundled, nothing to install first
# Neither bundles the AI model: setup downloads it on the user's PC (after a notice page; the user can skip it).
# The URL and SHA-256 setup uses come from tools\models.json.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$app = "$root\src\ArwDeck.App\ArwDeck.App.csproj"
[xml]$proj = Get-Content "$root\Directory.Build.props"
$version = ($proj.Project.PropertyGroup | Where-Object Version | Select-Object -First 1).Version
# Build number = commit count: grows with every commit, the same on any clone of the same commit.
$build = (git -C $root rev-list --count HEAD).Trim()
if ($LASTEXITCODE -or $build -notmatch '^\d+$') { throw "couldn't count commits for the build number (is git installed?)" }
$fullVersion = "$version.$build"
Write-Host "Arw Deck $fullVersion"

$m = Get-Content "$root\tools\models.json" -Raw | ConvertFrom-Json
if (@($m.ship).Count -ne 1) { throw "setup downloads exactly one model file; tools\models.json lists $(@($m.ship).Count)" }
$model = @($m.ship)[0]
$modelDefines = @(
    "/DModelUrl=https://huggingface.co/$($m.repo)/resolve/$($m.revision)/$($model.path)"
    "/DModelSha256=$($model.sha256)"
    "/DModelFile=$(Split-Path $model.path -Leaf)"
    "/DModelFolder=$($m.folder)"
    "/DModelRepo=$($m.repo)"
    "/DModelMB=$([math]::Round($model.bytes / 1MB))"
)

dotnet publish $app -c Release -r win-x64 --self-contained false -p:BuildNumber=$build `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "$root\dist"
if ($LASTEXITCODE) { throw "publish failed" }
dotnet publish $app -c Release -r win-x64 --self-contained true -p:BuildNumber=$build `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "$root\dist-standalone"
if ($LASTEXITCODE) { throw "standalone publish failed" }

$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 not found (https://jrsoftware.org/isdl.php)" }
& $iscc "/DAppVersion=$fullVersion" @modelDefines "$PSScriptRoot\arwdeck.iss"
if ($LASTEXITCODE) { throw "ISCC failed" }
& $iscc "/DAppVersion=$fullVersion" "/DStandalone=1" @modelDefines "$PSScriptRoot\arwdeck.iss"
if ($LASTEXITCODE) { throw "ISCC (standalone) failed" }

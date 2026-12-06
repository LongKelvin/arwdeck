# Builds two installers in installer\output:
#   darkslide-setup-<version>.exe             small, needs the .NET 10 Desktop Runtime
#   darkslide-setup-<version>-standalone.exe  self-contained, .NET bundled, nothing to install first
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$app = "$root\src\Darkslide.App\Darkslide.App.csproj"
[xml]$proj = Get-Content "$root\Directory.Build.props"
$version = ($proj.Project.PropertyGroup | Where-Object Version | Select-Object -First 1).Version

dotnet publish $app -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "$root\dist"
if ($LASTEXITCODE) { throw "publish failed" }
dotnet publish $app -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "$root\dist-standalone"
if ($LASTEXITCODE) { throw "standalone publish failed" }

$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 not found (https://jrsoftware.org/isdl.php)" }
& $iscc "/DAppVersion=$version" "$PSScriptRoot\darkslide.iss"
if ($LASTEXITCODE) { throw "ISCC failed" }
& $iscc "/DAppVersion=$version" "/DStandalone=1" "$PSScriptRoot\darkslide.iss"
if ($LASTEXITCODE) { throw "ISCC (standalone) failed" }

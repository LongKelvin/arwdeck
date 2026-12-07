# Builds the Linux (Wine) package: dist-linux\arwdeck\ and installer\output\arwdeck-<version>.<build>-linux-wine.tar.gz
#
# Arw Deck is a WPF app, so on Linux it runs under Wine. This build differs from the Windows standalone one in one way:
#   EnableCompressionInSingleFile=true. Wine (9.x) can't map the uncompressed bundle's embedded assemblies
#   ("Failed to load System.Private.CoreLib.dll ... Incorrect alignment 0x8007046C"); compressed ones are unpacked
#   into memory instead, which works. Windows builds stay uncompressed: compression costs ~0.2 s startup and ~75 MB RAM.
# The other Wine requirement (real Arial/Tahoma fonts for WPF) is handled at first run by arwdeck.sh.
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$app = "$root\src\ArwDeck.App\ArwDeck.App.csproj"
[xml]$proj = Get-Content "$root\Directory.Build.props"
$version = ($proj.Project.PropertyGroup | Where-Object Version | Select-Object -First 1).Version
$build = (git -C $root rev-list --count HEAD).Trim()
if ($LASTEXITCODE -or $build -notmatch '^\d+$') { throw "couldn't count commits for the build number (is git installed?)" }
$fullVersion = "$version.$build"
Write-Host "Arw Deck $fullVersion (Linux / Wine)"

$out = "$root\dist-linux\arwdeck"
if (Test-Path "$root\dist-linux") { Remove-Item "$root\dist-linux" -Recurse -Force }
dotnet publish $app -c Release -r win-x64 --self-contained true -p:BuildNumber=$build `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -o "$out\app"
if ($LASTEXITCODE) { throw "publish failed" }

# Like the Windows installer, don't ship the AI model (~170 MB): "arwdeck.sh --download-ai-model" fetches it.
# tools\models.json is the single source of the pinned URL and hash.
Remove-Item "$out\app\models" -Recurse -Force -ErrorAction SilentlyContinue
$m = Get-Content "$root\tools\models.json" -Raw | ConvertFrom-Json
if (@($m.ship).Count -ne 1) { throw "the launcher downloads exactly one model file; tools\models.json lists $(@($m.ship).Count)" }
$model = @($m.ship)[0]
$subst = @{
    '@MODEL_URL@'    = "https://huggingface.co/$($m.repo)/resolve/$($m.revision)/$($model.path)"
    '@MODEL_SHA256@' = $model.sha256
    '@MODEL_FILE@'   = Split-Path $model.path -Leaf
    '@MODEL_FOLDER@' = $m.folder
    '@MODEL_MB@'     = [string][math]::Round($model.bytes / 1MB)
}

# Launcher + desktop entry + readme. Write them with LF endings so bash and desktop files read them on Linux.
foreach ($f in 'arwdeck.sh', 'arwdeck.desktop', 'README.md') {
    # ReadAllText defaults to UTF-8; Windows PowerShell's Get-Content reads BOM-less UTF-8 as ANSI (→ became â†’)
    $text = [IO.File]::ReadAllText("$PSScriptRoot\$f") -replace "`r`n", "`n"
    if ($f -eq 'arwdeck.sh') { foreach ($k in $subst.Keys) { $text = $text.Replace($k, $subst[$k]) } }
    [IO.File]::WriteAllText("$out\$f", $text)
}
Copy-Item "$root\src\ArwDeck.Ai\ThirdParty\CLIP-LICENSE.txt" "$out\CLIP-LICENSE.txt"
Copy-Item "$root\brand\png\icon-256.png" "$out\arwdeck.png"

# Windows' own tar.exe (bsdtar); the archive unpacks to arwdeck/. Files made on NTFS carry no exec bit,
# so the README and the desktop entry run the launcher with "bash arwdeck.sh".
New-Item -ItemType Directory -Force "$root\installer\output" | Out-Null
$tgz = "$root\installer\output\arwdeck-$fullVersion-linux-wine.tar.gz"
& "$env:SystemRoot\System32\tar.exe" -czf $tgz -C "$root\dist-linux" arwdeck
if ($LASTEXITCODE) { throw "tar failed" }
Write-Host "-> $tgz"

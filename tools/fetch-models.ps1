# For developers: downloads the on-device AI model into models\<folder> (git-ignored), as pinned in tools\models.json
# (one revision, SHA-256 checked). The installer does not bundle the model: setup downloads it on the user's PC.
#   .\tools\fetch-models.ps1          what the app uses: the CLIP vision encoder (fp16, 168 MB)
#   .\tools\fetch-models.ps1 -Dev     also the text encoder + tokenizer (tools\promptgen and the AI tests need them)
param([switch]$Dev)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue' # Invoke-WebRequest is many times slower with the progress bar

$m = Get-Content (Join-Path $PSScriptRoot 'models.json') -Raw | ConvertFrom-Json
$dir = Join-Path (Split-Path $PSScriptRoot) "models\$($m.folder)"
$files = if ($Dev) { @($m.ship) + @($m.dev) } else { @($m.ship) }

New-Item -ItemType Directory -Force $dir | Out-Null
foreach ($f in $files) {
    $out = Join-Path $dir (Split-Path $f.path -Leaf)
    if ((Test-Path $out) -and (Get-FileHash -Algorithm SHA256 $out).Hash -eq $f.sha256) {
        Write-Host "ok        $(Split-Path $out -Leaf)"
        continue
    }
    Write-Host "download  $($f.path)"
    $tmp = "$out.part"
    Invoke-WebRequest "https://huggingface.co/$($m.repo)/resolve/$($m.revision)/$($f.path)" -OutFile $tmp
    $hash = (Get-FileHash -Algorithm SHA256 $tmp).Hash
    if ($hash -ne $f.sha256) { Remove-Item $tmp; throw "SHA-256 mismatch for $($f.path): got $hash" }
    Move-Item -Force $tmp $out
}
Write-Host "Models ready in $dir"

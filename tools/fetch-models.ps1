# Downloads the on-device AI model into models\clip-vit-b32 (git-ignored), pinned to one revision and checked by SHA-256.
#   .\tools\fetch-models.ps1          what the app ships: the CLIP vision encoder (fp16, 168 MB)
#   .\tools\fetch-models.ps1 -Dev     also the text encoder + tokenizer (tools\promptgen and the AI tests need them)
# Source: https://huggingface.co/Xenova/clip-vit-base-patch32 (ONNX export of OpenAI CLIP ViT-B/32, MIT licence).
param([switch]$Dev)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue' # Invoke-WebRequest is many times slower with the progress bar

$repo = 'Xenova/clip-vit-base-patch32'
$rev = '6b7c523703ae26e39be4b03774966f8571c7f523'
$dir = Join-Path (Split-Path $PSScriptRoot) 'models\clip-vit-b32'

$shipFiles = @(
    @{ Path = 'onnx/vision_model_fp16.onnx'; Sha256 = '35c4e0fb0aeee527dcde1693520b214a34424a786babd530f35366bad5844efd' }
)
$devFiles = @(
    @{ Path = 'onnx/text_model.onnx'; Sha256 = '3f6571f5bad13a97c469c1622e1cfc4d9aef78b79fdbfcff804ca357bfada8cc' }
    @{ Path = 'tokenizer.json'; Sha256 = 'f7f3b7af117d467b58374797691a6438d3e6b9e9cef800dfd5dced7f697a90cd' }
)
$files = if ($Dev) { $shipFiles + $devFiles } else { $shipFiles }

New-Item -ItemType Directory -Force $dir | Out-Null
foreach ($f in $files) {
    $out = Join-Path $dir (Split-Path $f.Path -Leaf)
    if ((Test-Path $out) -and (Get-FileHash -Algorithm SHA256 $out).Hash -eq $f.Sha256) {
        Write-Host "ok        $(Split-Path $out -Leaf)"
        continue
    }
    Write-Host "download  $($f.Path)"
    $tmp = "$out.part"
    Invoke-WebRequest "https://huggingface.co/$repo/resolve/$rev/$($f.Path)" -OutFile $tmp
    $hash = (Get-FileHash -Algorithm SHA256 $tmp).Hash
    if ($hash -ne $f.Sha256) { Remove-Item $tmp; throw "SHA-256 mismatch for $($f.Path): got $hash" }
    Move-Item -Force $tmp $out
}
Write-Host "Models ready in $dir"

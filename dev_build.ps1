# Dev build for local testing (no installer). Examples:
#   .\dev_build.ps1                  Debug build, then run the app
#   .\dev_build.ps1 -Release         Release build, then run (closer to what ships, faster)
#   .\dev_build.ps1 -NoRun           build only
#   .\dev_build.ps1 -Clean           clean first (stale bin/obj)
#   .\dev_build.ps1 -- D:\           anything after -- is passed to the app (e.g. a card folder to open)
param(
    [switch]$Release,
    [switch]$NoRun,
    [switch]$Clean,
    [Parameter(ValueFromRemainingArguments = $true)] [string[]]$AppArgs
)
$ErrorActionPreference = 'Stop'
$config = if ($Release) { 'Release' } else { 'Debug' }
$app = "$PSScriptRoot\src\SonyMediaManager.App\SonyMediaManager.App.csproj"
$exe = "$PSScriptRoot\src\SonyMediaManager.App\bin\$config\net10.0-windows\SonyMediaManager.exe"

# A running copy locks the exe and the build fails to overwrite it.
Get-Process SonyMediaManager -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$PSScriptRoot\*" } | ForEach-Object {
    Write-Host "Closing running dev instance (pid $($_.Id))"
    $_ | Stop-Process -Force
    $_.WaitForExit()
}

if ($Clean) {
    dotnet clean $app -c $config -v q -nologo
    if ($LASTEXITCODE) { throw "clean failed" }
}

Write-Host "Building $config..."
dotnet build $app -c $config -v q -nologo
if ($LASTEXITCODE) { throw "build failed" }

if (-not $NoRun) {
    Write-Host "Starting $exe"
    if ($AppArgs) { Start-Process $exe -ArgumentList $AppArgs } else { Start-Process $exe }
}

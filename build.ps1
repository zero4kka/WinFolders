param(
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$appProj = Join-Path $root "src\WinFolders\WinFolders.csproj"
$outDir = Join-Path $root "Release"

$scFlag = if ($SelfContained) { "true" } else { "false" }
$exeName = if ($SelfContained) { "WinFoldersSetup.exe" } else { "WinFoldersSetup-light.exe" }

New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$tmpDir = Join-Path $outDir "_tmp_$scFlag"
Remove-Item -Recurse -Force $tmpDir -ErrorAction SilentlyContinue

Write-Host "Publishing unified WinFolders binary (SelfContained=$scFlag)..." -ForegroundColor Cyan
$pubArgs = @(
    "publish", $appProj, "-c", "Release", "-r", "win-x64",
    "--self-contained", $scFlag,
    "-p:PublishSingleFile=true",
    "-p:IncludeNativeLibrariesForSelfExtract=true",
    "-p:DebugType=None",
    "-p:DebugSymbols=false",
    "-o", $tmpDir
)
if ($SelfContained) {
    $pubArgs += "-p:EnableCompressionInSingleFile=true"
}
& dotnet @pubArgs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$builtExe = Join-Path $tmpDir "WinFolders.exe"
$finalSetup = Join-Path $outDir $exeName
Copy-Item $builtExe $finalSetup -Force
Remove-Item -Recurse -Force $tmpDir

$mb = [math]::Round((Get-Item $finalSetup).Length / 1MB, 2)
Write-Host "Done! Unified single-runtime installer ready: $finalSetup ($mb MB)" -ForegroundColor Green

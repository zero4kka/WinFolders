param(
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$appProj = Join-Path $root "src\WinFolders\WinFolders.csproj"
$setupProj = Join-Path $root "src\WinFoldersSetup\WinFoldersSetup.csproj"
$pubApp = Join-Path $root "src\WinFolders\bin\Publish"
$payloadDir = Join-Path $root "src\WinFoldersSetup\Payload"
$payloadZip = Join-Path $payloadDir "payload.zip"
$outDir = Join-Path $root "Release"

$scFlag = if ($SelfContained) { "true" } else { "false" }

Remove-Item -Recurse -Force $pubApp, $outDir -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $payloadDir, $outDir | Out-Null

Write-Host "Publishing WinFolders (SelfContained=$scFlag)..." -ForegroundColor Cyan
dotnet publish $appProj -c Release -r win-x64 --self-contained $scFlag `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o $pubApp

Remove-Item $payloadZip -ErrorAction SilentlyContinue
Compress-Archive -Path "$pubApp\*" -DestinationPath $payloadZip -CompressionLevel Optimal

Write-Host "Publishing WinFoldersSetup..." -ForegroundColor Cyan
dotnet publish $setupProj -c Release -r win-x64 --self-contained $scFlag `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o $outDir

Write-Host "Done! Installer ready at: $outDir\WinFoldersSetup.exe" -ForegroundColor Green
